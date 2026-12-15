using System.Diagnostics.CodeAnalysis;
using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.VisualTree;
using Path = Avalonia.Controls.Shapes.Path;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Documents;

/// <summary>Owns rendered panes independently of document drafts.</summary>
internal sealed class DocumentViews
{
    private readonly Dictionary<BookSide, BookPaneViews> _panes = Enum.GetValues<BookSide>().ToDictionary( side => side, _ => new BookPaneViews() );
    private readonly List<IDisposable> _workspaceCleanup = [];
    private BookPaneViews? _buildingPane;

    internal BookPaneViews this[ BookSide side ] => _panes[ side ];

    internal Border? PdfHeader { get; set; }

    internal IEnumerable<DocumentFlowPanel> DesignFlows => _panes.Values.Select( pane => pane.DesignFlow ).OfType<DocumentFlowPanel>();

    internal IEnumerable<TextEditor> Editors => _panes.Values.SelectMany( pane => pane.Editors.Values );

    internal IEnumerable<( ( BookSide Side, string Path, int Index ) Key, Control Value )> Blocks =>
        _panes.SelectMany( pane => pane.Value.DesignBlocks.Select( block => ( ( pane.Key, block.Key.Path, block.Key.Index ), block.Value ) ) );

    internal ContentControl Render( BookSide side, Func<Control> build )
    {
        var previousPane = _buildingPane;
        _buildingPane = this[ side ];
        try
        {
            return _buildingPane.Render( build );
        }
        finally
        {
            _buildingPane = previousPane;
        }
    }

    internal bool IsCurrent( SourceBuffer buffer, TextEditor editor ) => this[ buffer.Side ].Editors.GetValueOrDefault( buffer.Path ) == editor;

    /// <summary>Runs a cleanup when the current views are rebuilt or closed.</summary>
    internal void Register( Action cleanup ) => Own( new Cleanup( cleanup ) );

    /// <summary>Disposes an object the current views own when they are rebuilt or closed.</summary>
    internal void Own( IDisposable owned )
    {
        if ( _buildingPane is null )
        {
            _workspaceCleanup.Add( owned );
        }
        else
        {
            _buildingPane.Own( owned );
        }
    }

    internal void UpdateHeaders( EditingSession? session, bool pdfFocused )
    {
        PdfHeader?.Classes.Set( StudioClasses.ActiveSource, pdfFocused );
        if ( session is null )
            return;

        var workspace = session.Workspace;
        foreach ( var ( side, pane ) in _panes )
        {
            if ( pane.Header is not { } header || session.BookFor( side ) is not { } book )
                continue;

            var path = side == workspace.ActiveSide ? workspace.ActivePath : workspace.ActiveResources.GetValueOrDefault( side );
            if ( path is null || !book.Resources.ContainsKey( path ) )
            {
                path = book.Documents is [ var first, .. ] ? first.Path : null;
            }
            if ( path is null )
                continue;

            var buffer = session.FindBuffer( side, path );
            header.Show( book, side, path, !pdfFocused && workspace.ActiveSide == side, buffer, workspace.Mode == WorkMode.Compare );
        }
    }

    internal void Clear()
    {
        foreach ( var pane in _panes.Values )
        {
            pane.Retire();
            pane.Book = null;
        }
        foreach ( var owned in _workspaceCleanup )
        {
            owned.Dispose();
        }
        _workspaceCleanup.Clear();
        PdfHeader = null;
    }

    /// <summary>A cleanup step that runs, in registration order with the objects the views own, when they retire.</summary>
    private sealed class Cleanup( Action run ) : IDisposable
    {
        public void Dispose() => run();
    }
}

internal sealed class BookPaneViews
{
    internal readonly Dictionary<string, TextEditor> Editors = [];
    private readonly Dictionary<string, RenderedDesignDocument> _currentDesign = [];
    private readonly HashSet<RenderedDesignDocument> _designDocuments = [];

    internal IEnumerable<( ( string Path, int Index ) Key, Control Value )> DesignBlocks => _currentDesign
        .SelectMany( entry => entry.Value.Blocks.Select( block => ( ( entry.Key, block.Key ),
            block.Value is DeferredDesignParagraph { Child: { } child } ? child : block.Value ) ) );

    internal IEnumerable<( IElement Element, SelectableTextBlock Display )> VisibleDesignText()
    {
        foreach ( var ( key, block ) in DesignBlocks )
        {
            if ( EditableDesignParagraph.DisplayOf( block ) is { } display )
            {
                yield return ( _currentDesign[ key.Path ].Model.Blocks[ key.Index ], display );
            }
        }
    }

    private readonly Dictionary<SourceBuffer, ( int Revision, DesignDocument Model )> _sourceModels = [];
    private readonly List<IDisposable> _cleanup = [];
    internal ScrollViewer? CodeScroll;
    internal ScrollViewer? DesignScroll;

    internal DocumentFlowPanel? DesignFlow => DesignScroll?.Content as DocumentFlowPanel;

    internal Book? Book;

    internal ContentControl? Host { get; private set; }

    internal BookPaneHeader? Header { get; set; }

    internal ContentControl Render( Func<Control> build )
    {
        var host = Retire() ?? new ContentControl();
        Host = host;
        try
        {
            host.Content = build();
            return host;
        }
        catch
        {
            Retire();
            throw;
        }
    }

    internal void Own( IDisposable owned ) => _cleanup.Add( owned );

    internal RenderedDesignDocument OpenDesign( SourceBuffer buffer, Book? book )
    {
        var document = new RenderedDesignDocument( buffer, book );
        _currentDesign[ buffer.Path ] = document;
        _designDocuments.Add( document );
        return document;
    }

    internal bool HasDesign( string path ) => _currentDesign.ContainsKey( path );

    internal bool HasCurrentDesign( SourceBuffer buffer ) => _currentDesign.GetValueOrDefault( buffer.Path )?.IsCurrent == true;

    /// <summary>
    /// The block as it is laid out in its flow, without realizing a deferred paragraph: its placeholder has the paragraph's
    /// place, so positions can be measured without keeping a paragraph that the viewport recycled.
    /// </summary>
    internal bool TryGetLaidOutDesignBlock( ( string Path, int Index ) location, [ NotNullWhen( true ) ] out Control? block )
    {
        block = _currentDesign.GetValueOrDefault( location.Path )?.Blocks.GetValueOrDefault( location.Index );
        return block is not null;
    }

    /// <summary>The block's paragraph control, realizing a deferred paragraph so it can be selected or edited.</summary>
    internal bool TryGetDesignBlock( ( string Path, int Index ) location, [ NotNullWhen( true ) ] out Control? block )
    {
        if ( !TryGetLaidOutDesignBlock( location, out block ) )
            return false;
        if ( block is not DeferredDesignParagraph deferred )
            return true;
        var unloaded = deferred.Child is null;
        block = deferred.Realize();
        if ( unloaded )
        {
            deferred.UpdateLayout();
        }
        return true;
    }

    internal void ScrollCodeLine( TextEditor editor, int offset, double fraction, double? horizontal = null )
    {
        var line = editor.Document.GetLineByOffset( offset ).LineNumber;
        var y = ( line - 1 + fraction ) * editor.TextArea.TextView.DefaultLineHeight;
        if ( CodeScroll is not { Content: Control surface } scroll )
        {
            ScrollNativeCode( editor, horizontal, y );
            return;
        }
        // The outer viewport owns this document position; retaining a native Y offset would add it a second time.
        ScrollNativeCode( editor, x: horizontal is not null ? 0 : null, y: 0 );
        scroll.Offset = new( horizontal ?? scroll.Offset.X, ( editor.TranslatePoint( default, surface )?.Y ?? 0 ) + y );
    }

    // AvaloniaEdit's offset methods only apply its template. Move the actual viewport.
    internal static void ScrollNativeCode( TextEditor editor, double? x = null, double? y = null )
    {
        editor.ApplyTemplate();
        var scroll = editor.TextArea.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault( s => s.GetVisualAncestors().Contains( editor ) );
        scroll?.Offset = new( x ?? scroll.Offset.X, y ?? scroll.Offset.Y );
    }

    internal Control? ScrollDesignBlock( string path, int index, double fraction )
    {
        if ( DesignScroll is not { } scroll || DesignBlockOffset( path, index, fraction ) is not { } offset )
            return null;
        scroll.Offset = new( scroll.Offset.X, offset );
        if ( TryGetDesignBlock( ( path, index ), out var target ) && scroll.Content is DocumentFlowPanel flow && offset < scroll.Extent.Height - scroll.Viewport.Height )
        {
            flow.RememberColumnBlock( target, fraction );
        }
        return target;
    }

    /// <summary>
    /// The Design viewport offset that shows a block with the given share of it above the viewport, within the scrollable
    /// range; it realizes a deferred paragraph so the offset is measured on its laid-out height.
    /// </summary>
    internal double? DesignBlockOffset( string path, int index, double fraction )
    {
        if ( DesignScroll is not { Content: DocumentFlowPanel flow } scroll ||
             !TryGetDesignBlock( ( path, index ), out var target ) || !target.GetVisualAncestors().Contains( flow ) )
            return null;
        var offset = ( target.TranslatePoint( default, flow )?.Y ?? 0 ) + fraction * target.Bounds.Height;
        return Math.Clamp( offset, 0, Math.Max( 0, scroll.Extent.Height - scroll.Viewport.Height ) );
    }

    internal void ReleaseDesign( RenderedDesignDocument document )
    {
        if ( !_designDocuments.Remove( document ) )
            return;
        if ( _currentDesign.GetValueOrDefault( document.Buffer.Path ) == document )
        {
            _currentDesign.Remove( document.Buffer.Path );
        }
        document.Dispose();
    }

    internal DesignDocument SourceModel( SourceBuffer buffer, Book? book )
    {
        if ( _sourceModels.TryGetValue( buffer, out var cached ) && cached.Revision == buffer.Revision )
            return cached.Model;
        cached.Model?.Dispose();
        cached = ( buffer.Revision, new DesignDocument( buffer.ValidPreview, book, buffer.Path ) );
        _sourceModels[ buffer ] = cached;
        return cached.Model;
    }

    internal ContentControl? Retire()
    {
        foreach ( var owned in _cleanup )
        {
            owned.Dispose();
        }
        _cleanup.Clear();
        var host = Host;
        Host = null;
        Header = null;
        host?.Content = null;
        Editors.Clear();
        DesignScroll = null;
        CodeScroll = null;
        foreach ( var cached in _sourceModels.Values )
        {
            cached.Model.Dispose();
        }
        _sourceModels.Clear();
        foreach ( var document in _designDocuments )
        {
            document.Dispose();
        }
        _designDocuments.Clear();
        _currentDesign.Clear();
        return host;
    }
}

internal sealed record BookPaneHeader( Border Heading, TextBlock BookName, TextBlock File, TextBlock Role, Path? Icon )
{
    internal void Show( Book book, BookSide side, string path, bool active, SourceBuffer? buffer, bool nameBook )
    {
        var readOnly = buffer?.ReadOnly ?? ( side == BookSide.Original || !book.CanEditSource( path ) );
        Icon?.Data = IconGeometry( readOnly ? "lock" : "edit" );

        var role = DocumentStatusText.EditState( readOnly, buffer?.Modified == true, buffer?.Error is not null );
        // Compare shows which file each role comes from in one trimmed label; one open book names its file beside the resource.
        File.Text = nameBook && book.Name != path ? UiText.Format( UiText.SourceFileAndResource, book.Name, path ) : path;
        BookName.Text = book.Name;
        BookName.IsVisible = !nameBook && book.Name != path;
        Role.Text = role;
        Heading.Classes.Set( StudioClasses.ActiveSource, active );
        Heading.Classes.Set( StudioClasses.ReadOnly, readOnly );
        Heading.Tag = new DocumentLocation( side, path );
        Describe( Heading, UiText.Format( UiText.BookSourceIdentity, UiText.Caption( side ), book.Name, path, role ) );
        var help = ( active ? UiText.ActiveSourceHelpPrefix : "" ) +
            ( buffer?.Modified == true ? buffer.Error is not null ? UiText.InvalidDraftHelpPrefix : UiText.DraftHelpPrefix : "" ) +
            ( readOnly ? UiText.ReadOnlySourceHeaderHelp : UiText.WritableSourceHeaderHelp );
        AutomationProperties.SetHelpText( Heading, help );
    }
}
