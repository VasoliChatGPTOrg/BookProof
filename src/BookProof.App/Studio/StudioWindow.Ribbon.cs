using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Control BuildRibbon( )
    {
        Ribbon = Named( "StudioRibbon", new TabControl
        {
            SelectedIndex = 3,
            Classes =
            {
                "studio-ribbon"
            }
        } );
        Ribbon.Items.Add( RibbonTab( "File",
            Group( "Sources", Cmd( "open-original", "Original", "open" ), Cmd( "open-revision", "Revision", "document" ), Cmd( "open-pdf", "PDF source", "pdf-source" ) ),
            Group( "Project", Cmd( "open-project", "Open project", "folder" ), Cmd( "save", "Save", "save" ), Cmd( "export", "Export EPUB", "export-epub", true ) ) ) );
        Ribbon.Items.Add( RibbonTab( "Home",
            Group( "Clipboard", Cmd( "cut", "Cut", "cut" ), Cmd( "copy", "Copy", "copy" ), Cmd( "paste", "Paste", "paste" ) ),
            Group( "Font",
new StackPanel
{
    Spacing = 3,
    Children =
    {
        Row( Choice( "Font", "Georgia", "Serif", "Sans" ), Choice( "Font size", "12", "14", "16" ) ),
        Row( IconCommand( "bold", "Bold", "bold" ), IconCommand( "italic", "Italic", "italic" ), IconCommand( "underline", "Underline", "underline" ) )
    }
} ),
            Group( "Paragraph",
new StackPanel
{
    Spacing = 3,
    Children =
    {
        Row( IconCommand( "align-left", "Align left", "align-left" ), IconCommand( "align-center", "Center", "align-center" ), IconCommand( "justify", "Justify", "justify" ) ),
        Row( IconCommand( "list", "List", "list" ), Cmd( "find", "Find", "search" ) )
    }
} ),
            Group( "Styles", BuildStyleGallery( ) ) ) );
        Ribbon.Items.Add( RibbonTab( "Insert",
Group( "Content",
Cmd( "insert-link", "Link", "link" ),
Cmd( "insert-image", "Image", "image" ),
Cmd( "insert-table", "Table", "table" ),
Cmd( "insert-footnote", "Footnote", "footnote" ),
Cmd( "insert-page", "Page marker", "page-anchor" ) ) ) );
        Ribbon.Items.Add( RibbonTab( "Compare",
            Group( "Sources", Cmd( "open-original", "Original", "document" ), Cmd( "open-revision", "Revision", "document" ), Cmd( "open-pdf", "PDF source", "pdf-source" ) ),
            Group( "Changes", Cmd( "previous", "Previous", "previous" ), Cmd( "next", "Next", "next" ), Cmd( "accept", "Accept", "accept" ), Cmd( "restore", "Reject", "reject" ) ),
            Group( "Review", Cmd( "reviewed", "Mark reviewed", "reviewed" ), CompareOptionsMenu( ) ),
            Group( "Comparison", Cmd( "two-way", "2-way", "compare" ), Cmd( "three-way", "3-way", "three-way" ) ) ) );
        Ribbon.Items.Add( RibbonTab( "Review",
Group( "Changes", Cmd( "previous", "Previous", "previous" ), Cmd( "next", "Next", "next" ), Cmd( "reviewed", "Reviewed", "reviewed" ), Cmd( "restore", "Restore original", "restore" ) ),
            Group( "History", Cmd( "undo", "Undo", "undo" ), Cmd( "redo", "Redo", "redo" ) ),
Group( "Proofing", Cmd( "validation", "Validation", "validation" ), Cmd( "report", "Report JSON", "report" ), LanguageMenu( ) ) ) );
        Ribbon.Items.Add( RibbonTab( "EPUB",
Group( "Source", Cmd( "format-source", "Format source", "format-source" ), Cmd( "clean-html", "Clean HTML", "clean-html" ), Cmd( "apply-drafts", "Apply drafts", "accept" ), Cmd( "discard-draft", "Discard draft", "restore" ) ),
            Group( "Book", Cmd( "toc", "Contents", "outline" ), Cmd( "metadata", "Metadata", "metadata" ), Cmd( "stylesheet", "Stylesheet", "stylesheet" ) ) ) );
        Ribbon.Items.Add( RibbonTab( "View",
            Group( "Document",
Menu( "Presentation",
( "Pages", "pages" ),
( "Continuous", "continuous" ),
( "Current HTML", "current-html" ),
( "Entire EPUB", "entire-epub" ),
( "Ruler", "ruler" ),
( "Document view preferences…", "document-view-preferences" ),
( "Code and Split preferences…", "source-view-preferences" ),
( "Reset paper and zoom", "reset-document-view" ) ),
Menu( "Mode", ( "Edit", "mode-edit" ), ( "Compare", "mode-compare" ) ),
Cmd( "sync", "Sync scrolling", "sync" ) ),
            Group( "Workspace",
PanelMenu( ),
Cmd( "tool-docking", "Dock tools…", "dock" ),
Menu( "Layouts", ( "Edit", "layout-edit" ), ( "Compare", "layout-compare" ), ( "PDF 3-way", "layout-pdf" ), ( "Save current layout", "layout-save" ), ( "Reset current layout", "layout-reset" ) ),
Cmd( "collapse-ribbon", "Collapse ribbon", "chevron-down" ) ),
            Group( "Appearance", Menu( "Theme", ( "Light", "theme-light" ), ( "Dark", "theme-dark" ), ( "System", "theme-system" ), ( "Dark document paper", "paper-theme" ) ) ) ) );
        var host = new Grid( );
        host.Children.Add( Ribbon );
        var collapse = IconCommand( "collapse-ribbon", "Collapse ribbon", "chevron-down" );
        collapse.Classes.Add( "studio-ribbon-toggle" );
        host.Children.Add( new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness( 0, 1, 8, 0 ),
            Children =
            {
                collapse,
                OutlineCommand( "save", "Save", "save" ),
                Cmd( "export", "Export EPUB", "export-epub", true )
            }
        } );
        Ribbon.SelectedIndex = Screen is "edit" or "split" ? 1:3;
        SetRibbonCollapsed( State.RibbonCollapsed );
        return host;
    }

    private Control BuildStyleGallery( )
    {
        var gallery = Named( "StudioStyleGallery", new ContentControl( ) );
        gallery.Content = StyleGalleryContent( BookStyles.Defaults );
        return gallery;
    }

    private Menu PanelMenu( )=>Menu( "Panels",
( "Changes", "focus-changes" ),
( "Book", "focus-book" ),
( "Inspector", "focus-inspector" ),
( "Hide Inspector", "hide-inspector" ),
( "Correction", "focus-correction" ),
( "Validation", "focus-validation" ),
( "Find in EPUB", "focus-find" ),
( "PDF alignment", "focus-pdf-alignment" ),
( "Resize source columns…", "focus-source-divider" ),
( "Balance source columns", "balance-source-columns" ),
( "Automatic panel layout", "auto-panels" ) );

    private Button IconCommand( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Content = Glyph( icon );
        button.Width = 28;
        button.MinHeight = 25;
        button.Padding = new Thickness( 4 );
        return button;
    }

    private Button OutlineCommand( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Classes.Remove( "studio-command" );
        button.Classes.Add( "studio-outline" );
        return button;
    }

    private static Control Group( string label, params Control[ ] controls )
    {
        var grid = new Grid
        {
            RowDefinitions = new( "55,13" ),
            Height = 68
        };
        grid.Children.Add( Row( controls ) );
        Place( grid, new TextBlock
        {
            Text = label,
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            Classes =
            {
                "studio-muted"
            }
        }, 1 );
        return new Border
        {
            Classes =
            {
                "studio-group"
            },
            BorderThickness = new Thickness( 0, 0, 1, 0 ),
            Padding = new Thickness( 12, 0 ),
            Child = grid
        };
    }

    private Control RibbonTab( string name, params Control[ ] groups )
    {
        var content = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        content.Children.Add( new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = Row( groups )
        } );
        Place( content, PanelMenu( ), 0, 1 );
        return new TabItem
        {
            Header = name,
            Content = content
        };
    }

    private void AttachRibbonActions( )
    {
        Ribbon.SelectionChanged += ( _, _ )=>
        {
            State.RibbonTab = Ribbon.SelectedIndex;
            SetRibbonCollapsed( false );
        };
        Ribbon.AddHandler( PointerPressedEvent,
( _, e )=>
        {
            var header = ( e.Source as Visual )?.GetSelfAndVisualAncestors( ).OfType<TabItem>( ).FirstOrDefault( t=>Ribbon.Items.Contains( t ) );
            if ( header == null )
                return;
            SetRibbonCollapsed( e.ClickCount == 2 ? ! State.RibbonCollapsed:false );
            if ( e.ClickCount == 2 )
            {
                e.Handled = true;
            }
        },
RoutingStrategies.Tunnel,
true );
        AddHandler( KeyDownEvent,
( _, e )=>
        {
            if ( e.Key != Key.F1 || ! e.KeyModifiers.HasFlag( KeyModifiers.Control ) && ! e.KeyModifiers.HasFlag( KeyModifiers.Meta ) )
                return;
            e.Handled = true;
            SetRibbonCollapsed( ! State.RibbonCollapsed );
        },
RoutingStrategies.Tunnel,
true );
        SetRibbonCollapsed( State.RibbonCollapsed );
    }

    private void SetRibbonCollapsed( bool collapsed )
    {
        State.RibbonCollapsed = collapsed;
        Ribbon.Classes.Set( "collapsed", collapsed );
        var label = collapsed ? "Expand ribbon":"Collapse ribbon";
        foreach ( var button in ( Commands.GetValueOrDefault( "collapse-ribbon" ) ?? [ ] ).OfType<Button>( ) )
        {
            var icon = Glyph( "chevron-down" );
            if ( ! collapsed )
            {
                icon.RenderTransform = new RotateTransform( 180 );
            }

            button.Content = button.Classes.Contains( "studio-ribbon-toggle" ) ? icon:Row( icon, Text( label ) );
            AutomationProperties.SetName( button, label );
            ToolTip.SetTip( button, label + " (Ctrl+F1)" );
        }
    }
}
