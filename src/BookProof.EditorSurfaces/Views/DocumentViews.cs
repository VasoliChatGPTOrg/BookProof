using System.Diagnostics.CodeAnalysis;
using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.VisualTree;
using Path = Avalonia.Controls.Shapes.Path;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Owns rendered panes independently of document drafts.</summary>
public sealed class DocumentViews
{
    private readonly Dictionary<BookSide, BookPaneViews> _panes = Enum.GetValues<BookSide>().ToDictionary( side => side, _ => new BookPaneViews() );
    private readonly Dictionary<DocumentViewState, TextEditor> _beside = [];
    private readonly List<IDisposable> _workspaceCleanup = [];
    private BookPaneViews? _buildingPane;

    public BookPaneViews this[ BookSide side ] => _panes[ side ];

    public Border? PdfHeader { get; set; }

    public IEnumerable<DocumentFlowPanel> DesignFlows => _panes.Values.Select( pane => pane.DesignFlow ).OfType<DocumentFlowPanel>();

    /// <summary>Whether uniform typography has given the two texts the same rows, so equal heights show the same place of both.</summary>
    public bool SameRows => _panes.Values.All( pane => pane.DesignFlow is { ComparisonAlignment.Level: true } );

    public IEnumerable<TextEditor> Editors => _panes.Values.SelectMany( pane => pane.Editors.Values );

    public IEnumerable<( ( BookSide Side, string Path, int Index ) Key, Control Value )> Blocks =>
        _panes.SelectMany( pane => pane.Value.DesignBlocks.Select( block => ( ( pane.Key, block.Key.Path, block.Key.Index ), block.Value ) ) );

    public ContentControl Render( BookSide side, Func<Control> build )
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

    public bool IsCurrent( SourceBuffer buffer, TextEditor editor ) => this[ buffer.Side ].Editors.GetValueOrDefault( buffer.Path ) == editor || _beside.ContainsValue( editor );

    /// <summary>The Code editor of a draft in which the reader works: the one beside the pane once it had the keyboard last (#623), otherwise the one of the pane.</summary>
    public TextEditor? CodeInUse( WorkspaceState state, SourceBuffer buffer ) =>
        state.ViewBeside( buffer.Side, buffer.Path ) is { } beside ? _beside.GetValueOrDefault( beside ) : this[ buffer.Side ].Editors.GetValueOrDefault( buffer.Path );

    /// <summary>Adds the Code editor of a view beside the pane, until the owner of the view releases it.</summary>
    internal void AddBeside( DocumentViewState view, TextEditor editor, Action<Action> releaseWith )
    {
        _beside[ view ] = editor;
        releaseWith( () => _beside.Remove( view ) );
    }

    /// <summary>Runs a cleanup when the current views are rebuilt or closed.</summary>
    public void Register( Action cleanup ) => Own( new Cleanup( cleanup ) );

    /// <summary>Disposes an object the current views own when they are rebuilt or closed.</summary>
    public void Own( IDisposable owned )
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

    public void UpdateHeaders( EditingSession? session, bool pdfFocused )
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

    public void Clear()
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

public sealed class BookPaneViews
{
    public Dictionary<string, TextEditor> Editors { get; } = [];

    private readonly Dictionary<string, RenderedDesignDocument> _currentDesign = [];
    private readonly List<DocumentFlowRenderer> _designPages = [];
    private readonly HashSet<RenderedDesignDocument> _designDocuments = [];

    public IEnumerable<( ( string Path, int Index ) Key, Control Value )> DesignBlocks => _currentDesign.Values.SelectMany( document => document.DesignBlocks );

    public IEnumerable<( IElement Element, SelectableTextBlock Display )> VisibleDesignText()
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

    public ScrollViewer? CodeScroll { get; set; }
    public ScrollViewer? DesignScroll { get; set; }

    public DocumentFlowPanel? DesignFlow => DesignScroll?.Content as DocumentFlowPanel;

    public Book? Book { get; set; }

    public ContentControl? Host { get; private set; }

    /// <summary>The second view of a split document (#623), which stands in the pane and has the keyboard for itself.</summary>
    public Control? Second { get; set; }

    /// <summary>Whether the pane's own views have the keyboard.</summary>
    public bool HasKeyboard => Host is { IsKeyboardFocusWithin: true } && Second is not { IsKeyboardFocusWithin: true };

    public BookPaneHeader? Header { get; set; }

    public ContentControl Render( Func<Control> build )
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

    public void Own( IDisposable owned ) => _cleanup.Add( owned );

    public RenderedDesignDocument OpenDesign( SourceBuffer buffer, Book? book )
    {
        var document = new RenderedDesignDocument( buffer, book );
        _currentDesign[ buffer.Path ] = document;
        _designDocuments.Add( document );
        return document;
    }

    /// <summary>Adds the pages of a Design view, which then show every comparison that the pane gets.</summary>
    internal void AddDesignPages( DocumentFlowRenderer pages ) => _designPages.Add( pages );

    /// <summary>Shows another comparison in the Design pages without rebuilding them (#739).</summary>
    public void Compare( Comparison? comparison )
    {
        foreach ( var pages in _designPages )
        {
            pages.Compare( comparison );
        }
    }

    public bool HasDesign( string path ) => _currentDesign.ContainsKey( path );

    public bool HasCurrentDesign( SourceBuffer buffer ) => _currentDesign.GetValueOrDefault( buffer.Path )?.IsCurrent == true;

    /// <summary>
    /// The block as it is laid out in its flow, without realizing a deferred paragraph: its placeholder has the paragraph's
    /// place, so positions can be measured without keeping a paragraph that the viewport recycled.
    /// </summary>
    public bool TryGetLaidOutDesignBlock( ( string Path, int Index ) location, [ NotNullWhen( true ) ] out Control? block )
    {
        block = _currentDesign.GetValueOrDefault( location.Path )?.Blocks.GetValueOrDefault( location.Index );
        return block is not null;
    }

    /// <summary>The block's paragraph control, realizing a deferred paragraph so it can be selected or edited.</summary>
    public bool TryGetDesignBlock( ( string Path, int Index ) location, [ NotNullWhen( true ) ] out Control? block )
    {
        block = _currentDesign.GetValueOrDefault( location.Path )?.RealizeBlock( location.Index );
        return block is not null;
    }

    /// <summary>The height in the text of an editor at which the line of a source offset has the given share above it.</summary>
    public static double CodeLineTop( TextEditor editor, int offset, double fraction ) =>
        ( editor.Document.GetLineByOffset( offset ).LineNumber - 1 + fraction ) * editor.TextArea.TextView.DefaultLineHeight;

    public void ScrollCodeLine( TextEditor editor, int offset, double fraction, double? horizontal = null )
    {
        var y = CodeLineTop( editor, offset, fraction );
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
    public static void ScrollNativeCode( TextEditor editor, double? x = null, double? y = null )
    {
        editor.ApplyTemplate();
        var scroll = editor.TextArea.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault( s => s.GetVisualAncestors().Contains( editor ) );
        scroll?.Offset = new( x ?? scroll.Offset.X, y ?? scroll.Offset.Y );
    }

    public Control? ScrollDesignBlock( string path, int index, double fraction, bool offBand = true ) =>
        _currentDesign.GetValueOrDefault( path )?.ScrollDesignBlock( DesignScroll, index, fraction, offBand );

    public double? DesignBlockOffset( string path, int index, double fraction, double spaceLeft = 0 ) =>
        _currentDesign.GetValueOrDefault( path )?.DesignBlockOffset( DesignScroll, index, fraction, spaceLeft, DesignBlocks.Select( block => block.Value ) );

    public void ReleaseDesign( RenderedDesignDocument document )
    {
        if ( !_designDocuments.Remove( document ) )
            return;
        if ( _currentDesign.GetValueOrDefault( document.Buffer.Path ) == document )
        {
            _currentDesign.Remove( document.Buffer.Path );
        }
        document.Dispose();
    }

    public DesignDocument SourceModel( SourceBuffer buffer, Book? book )
    {
        if ( _sourceModels.TryGetValue( buffer, out var cached ) && cached.Revision == buffer.Revision )
            return cached.Model;
        cached.Model?.Dispose();
        cached = ( buffer.Revision, new DesignDocument( buffer.ValidPreview, book, buffer.Path ) );
        _sourceModels[ buffer ] = cached;
        return cached.Model;
    }

    public ContentControl? Retire()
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
        _designPages.Clear();
        return host;
    }
}

public sealed record BookPaneHeader( Border Heading, TextBlock BookName, TextBlock File, TextBlock Role, Path? Icon )
{
    public void Show( Book book, BookSide side, string path, bool active, SourceBuffer? buffer, bool nameBook )
    {
        var readOnly = buffer?.ReadOnly ?? ( side == BookSide.Original || !book.CanEditSource( path ) );
        Icon?.Data = IconGeometry( readOnly ? "lock" : "edit" );

        var role = DocumentEditState.Caption( readOnly, buffer?.Modified == true, buffer?.Error is not null );
        // Compare shows which file each role comes from in one trimmed label; one open book names its file beside the resource.
        File.Text = nameBook && book.Name != path ? ControlsText.Format( DocumentSurfacesText.SourceFileAndResource, book.Name, path ) : path;
        BookName.Text = book.Name;
        BookName.IsVisible = !nameBook && book.Name != path;
        Role.Text = role;
        Heading.Classes.Set( StudioClasses.ActiveSource, active );
        Heading.Classes.Set( StudioClasses.ReadOnly, readOnly );
        Heading.Tag = new DocumentLocation( side, path );
        Describe( Heading, ControlsText.Format( DocumentSurfacesText.BookSourceIdentity, side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, book.Name, path, role ) );
        var help = ( active ? DocumentSurfacesText.ActiveSourceHelpPrefix : "" ) +
            ( buffer?.Modified == true ? buffer.Error is not null ? DocumentSurfacesText.InvalidDraftHelpPrefix : DocumentSurfacesText.DraftHelpPrefix : "" ) +
            ( readOnly ? DocumentSurfacesText.ReadOnlySourceHeaderHelp : DocumentSurfacesText.WritableSourceHeaderHelp );
        AutomationProperties.SetHelpText( Heading, help );
    }
}
