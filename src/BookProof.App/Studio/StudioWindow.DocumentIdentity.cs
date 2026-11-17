using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Data;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private sealed record BookSourceHeader( Border Heading, TextBlock File, TextBlock Role, Viewbox Icon );
    private Border? _pdfSourceHeader;
    private readonly Dictionary<BookSide, BookSourceHeader> _sourceHeaders = [];

    private void AttachBookSourceHeader( BookSide side, Border heading, TextBlock file, TextBlock role, Viewbox icon )
    {
        var header = new BookSourceHeader( heading, file, role, icon );
        _sourceHeaders[ side ] = header;
        heading.Name = $"Studio{side}SourceHeader";
        file.Name = $"Studio{side}SourceFile";
        role.Name = $"Studio{side}SourceRole";
        Views.Register( () =>
        {
            if ( _sourceHeaders.GetValueOrDefault( side ) == header )
            {
                _sourceHeaders.Remove( side );
            }
        } );
        UpdateBookSourceHeaders();
    }

    private void UpdateBookSourceHeaders()
    {
        _pdfSourceHeader?.Classes.Set( "studio-active-source", _pdfFocused );
        foreach ( var ( side, header ) in _sourceHeaders )
        {
            if ( Session?.BookFor( side ) is not { } book )
                continue;
            var path = side == State.ActiveSide ? State.ActivePath:State.ActiveResources.GetValueOrDefault( side );
            if ( path == null || !book.Resources.ContainsKey( path ) )
            {
                path = book.Documents.FirstOrDefault()?.Path;
            }

            if ( path == null )
                continue;
            var buffer = Session.Buffers.FirstOrDefault( item => item.Side == side && item.Path == path );
            var readOnly = buffer?.ReadOnly ?? ( side == BookSide.Original || book.AllDocuments.All( document => document.Path != path ) );
            if ( header.Icon.Child is Avalonia.Controls.Shapes.Path icon )
            {
                icon.Data = IconGeometries[ readOnly ? "lock":"edit" ];
            }

            SetChromeText( header.File, path );
            SetChromeText( header.Role, readOnly ? "Read-only":"Editable" );
            header.Heading.Classes.Set( "studio-active-source", !_pdfFocused && State.ActiveSide == side );
            header.Heading.Classes.Set( "studio-read-only", readOnly );
            var identity = $"{side} · {book.Name} · {path} · {header.Role.Text}";
            header.Heading.Tag = new DocumentLocation( side, path );
            ToolTip.SetTip( header.Heading, identity );
            AutomationProperties.SetName( header.Heading, identity );
            var state = ( !_pdfFocused && State.ActiveSide == side ? "Active source. ":"" ) + ( buffer?.Modified == true ? buffer.Error != null ? "Invalid unapplied draft. ":"Unapplied draft. ":"" );
            AutomationProperties.SetHelpText( header.Heading, state + ( readOnly ? "Select and copy text. This source cannot be changed.":"Edits change the revision draft. Apply, Save and Export never overwrite the original source." ) );
        }
    }

    private void UpdateDocumentTabState( TabItem tab )
    {
        if ( tab.Tag is not DocumentLocation location || Session?.BookFor( location.Side ) is not { } book )
            return;
        var buffer = Session.Buffers.FirstOrDefault( item => item.Side == location.Side && item.Path == location.Path );
        var readOnly = buffer?.ReadOnly ?? ( location.Side == BookSide.Original || book.AllDocuments.All( document => document.Path != location.Path ) );
        UpdateDocumentTabState( tab, buffer, readOnly );
    }
    private static void UpdateDocumentTabState( TabItem tab, SourceBuffer? buffer, bool readOnly )
    {
        var location = ( DocumentLocation ) tab.Tag!;
        var draft = buffer?.Modified == true;
        var invalid = draft && buffer?.Error != null;
        tab.Classes.Set( "studio-draft", draft );
        tab.Classes.Set( "studio-read-only", readOnly );
        if ( tab.Header is TextBlock label )
        {
            SetChromeText( label, System.IO.Path.GetFileName( location.Path ) + ( draft ? " ●":"" ) );
        }

        var state = readOnly ? "Read-only. Select and copy text.":invalid ? "Invalid unapplied draft. Fix the source before Apply, Save or Export.":draft ? "Unapplied draft. Apply updates the book; Save also persists the project.":"Editable. No unapplied draft.";
        AutomationProperties.SetHelpText( tab, ( tab.IsSelected ? "Active document. ":"" ) + state );
    }
    private void UpdateDocumentTabStates()
    {
        if ( Session == null )
            return;
        var buffers = Session.Buffers.ToDictionary( buffer => ( buffer.Side, buffer.Path ) );
        var editable = Session.Project.After?.AllDocuments.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal ) ?? [];
        foreach ( var tab in DocumentTabs.Items.OfType<TabItem>() )
        {
            if ( tab.Tag is DocumentLocation location )
            {
                var buffer = buffers.GetValueOrDefault( ( location.Side, location.Path ) );
                UpdateDocumentTabState( tab, buffer, buffer?.ReadOnly ?? ( location.Side == BookSide.Original || !editable.Contains( location.Path ) ) );
            }
        }
    }

    private static TextBlock ChromeText( string value, string? kind = null, double maxWidth = double.PositiveInfinity )
    {
        var text = Text( value, kind );
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.TextWrapping = TextWrapping.NoWrap;
        text.MaxLines = 1;
        text.MinWidth = 0;
        text.MaxWidth = maxWidth;
        text.ClipToBounds = true;
        text.PropertyChanged += ( _, e ) =>
        {
            if ( e.Property == TextBlock.TextProperty )
            {
                ToolTip.SetTip( text, text.Text );
                AutomationProperties.SetName( text, text.Text ?? "" );
            }
        };
        SetChromeText( text, value );
        return text;
    }
    private static void SetChromeText( TextBlock text, string value )
    {
        text.Text = value;
        Describe( text, value );
    }
    private TabItem DocumentTab( BookSide side, string path )
    {
        var tab = new TabItem
        {
            Classes =
            {
                "studio-document-tab"
            },
            Header = ChromeText( System.IO.Path.GetFileName( path ), maxWidth:190 ),
            MaxWidth = 230,
            Tag = new DocumentLocation( side, path )
        };
        var label = $"{side} · {path}";
        Describe( tab, label );
        UpdateDocumentTabState( tab );
        AttachDocumentTab( tab, new( side, path ) );
        return tab;
    }
    private static IDataTemplate TreeChromeHeader( TreeView tree, int depth ) => new FuncDataTemplate<string>( ( value, _ ) =>
    {
        var label = ChromeText( value ?? "" );
        label.Bind( TextBlock.MaxWidthProperty,
new Binding( "Bounds.Width" )
{
    Source = tree,
    Converter = new FuncValueConverter<double, double>( width => Math.Max( 24, width - 32 - depth * 18 ) )
} );
        return label;
    } );

    private static void AttachOriginalReading( SelectableTextBlock display, SourceBuffer buffer )
    {
        AutomationProperties.SetHelpText( display, $"Read-only original · {buffer.Path}. Select text to copy with Ctrl/Cmd+C or the context menu. Book content cannot be edited here." );
        var copy = new MenuItem
        {
            Header = "Copy selected text"
        };
        var all = new MenuItem
        {
            Header = "Select paragraph"
        };
        copy.Click += ( _, _ ) => display.Copy();
        all.Click += ( _, _ ) => display.SelectAll();
        var menu = new ContextMenu
        {
            Items =
            {
                copy,
                all
            }
        };
        menu.Opening += ( _, _ ) => copy.IsEnabled = display.CanCopy;
        display.ContextMenu = menu;
    }

    private const string ResourceEditingHelp = "Each HTML resource has its own editor and draft. Selection, typing, paste and paragraph edits stay within that file. Joining or splitting EPUB files requires a separate structural command and is not available here.";
    private TextBlock ResourceBoundary( SourceBuffer buffer, bool design = false )
    {
        var inSpine = Session.BookFor( buffer.Side )!.Documents.Any( document => document.Path == buffer.Path );
        var caption = inSpine ? design ? " · Chapter boundary":" · Source document":" · Auxiliary HTML · outside the spine";
        var label = ChromeText( buffer.Path + caption, "muted" );
        if ( design )
        {
            label.Margin = new Avalonia.Thickness( 0, 12, 0, 4 );
        }

        label.Tag = new DocumentLocation( buffer.Side, buffer.Path );
        AutomationProperties.SetName( label, $"{buffer.Side} resource boundary: {buffer.Path}" );
        AutomationProperties.SetHelpText( label, ResourceEditingHelp );
        ToolTip.SetTip( label, buffer.Path + "\n" + ResourceEditingHelp );
        return label;
    }
}
