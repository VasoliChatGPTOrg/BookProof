using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private ContentControl _styleGalleryControl = null!;

    private Control BuildRibbon()
    {
        Ribbon = Named( "StudioRibbon", new TabControl
        {
            SelectedIndex = 3,
            Classes = { "studio-ribbon" }
        } );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.File,
            UiText.File,
            Group( UiText.Sources, Cmd( "open-original", UiText.Original, "open" ), Cmd( "open-revision", UiText.Revision, "document" ), Cmd( "open-pdf", UiText.PDFSource, "pdf-source" ) ),
            Group( UiText.Project, Cmd( "open-project", UiText.OpenProject, "folder" ), Cmd( "save", UiText.Save, "save" ), Cmd( "export", UiText.ExportEPUB, "export-epub", true ) ) ) );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.Home,
            UiText.Home,
            Group( UiText.Clipboard, Cmd( "cut", UiText.Cut, "cut" ), Cmd( "copy", UiText.Copy, "copy" ), Cmd( "paste", UiText.Paste, "paste" ) ),
            Group( UiText.Font,
                new StackPanel
                {
                    Classes = { "studio-ribbon-stack" },
                    Children =
                    {
                        Row( Choice( UiText.Font, "Georgia", UiText.SerifFontFamily, UiText.SansFontFamily ), Choice( UiText.FontSize, "12", "14", "16" ) ),
                        Row( IconCommand( "bold", UiText.Bold, "bold" ), IconCommand( "italic", UiText.Italic, "italic" ), IconCommand( "underline", UiText.Underline, "underline" ) )
                    }
                } ),
            Group( UiText.Paragraph,
                new StackPanel
                {
                    Classes = { "studio-ribbon-stack" },
                    Children =
                    {
                        Row( IconCommand( "align-left", UiText.AlignLeft, "align-left" ), IconCommand( "align-center", UiText.Center, "align-center" ), IconCommand( "justify", UiText.Justify, "justify" ) ),
                        Row( IconCommand( "list", UiText.List, "list" ), Cmd( "find", UiText.Find, "search" ) )
                    }
                } ),
            Group( UiText.Styles, BuildStyleGallery() ) ) );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.Insert,
            UiText.Insert,
            Group( UiText.Content,
                Cmd( "insert-link", UiText.Link, "link" ),
                Cmd( "insert-image", UiText.Image, "image" ),
                Cmd( "insert-table", UiText.Table, "table" ),
                Cmd( "insert-footnote", UiText.Footnote, "footnote" ),
                Cmd( "insert-page", UiText.PageMarker, "page-anchor" ) ) ) );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.Compare,
            UiText.Compare,
            Group( UiText.Sources, Cmd( "open-original", UiText.Original, "document" ), Cmd( "open-revision", UiText.Revision, "document" ), Cmd( "open-pdf", UiText.PDFSource, "pdf-source" ) ),
            Group( UiText.Changes,
                Cmd( "previous", UiText.Previous, "previous" ),
                Cmd( "next", UiText.Next, "next" ),
                Cmd( "accept", UiText.Accept, "accept" ),
                Cmd( "restore", UiText.Reject, "reject" ) ),
            Group( UiText.Review, Cmd( "reviewed", UiText.MarkReviewed, "reviewed" ), CompareOptionsMenu() ),
            Group( UiText.Comparison, Cmd( "two-way", UiText.Label2Way, "compare" ), Cmd( "three-way", UiText.Label3Way, "three-way" ) ) ) );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.Review,
            UiText.Review,
            Group( UiText.Changes,
                Cmd( "previous", UiText.Previous, "previous" ),
                Cmd( "next", UiText.Next, "next" ),
                Cmd( "reviewed", UiText.Reviewed, "reviewed" ),
                Cmd( "restore", UiText.RestoreOriginal, "restore" ) ),
            Group( UiText.History, Cmd( "undo", UiText.Undo, "undo" ), Cmd( "redo", UiText.Redo, "redo" ) ),
            Group( UiText.Proofing, Cmd( "validation", UiText.Validation, "validation" ), Cmd( "report", UiText.ReportJSON, "report" ), LanguageMenu() ) ) );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.Epub,
            UiText.EPUB,
            Group( UiText.Source,
                Cmd( "format-source", UiText.FormatSource, "format-source" ),
                Cmd( "clean-html", UiText.CleanHTML, "clean-html" ),
                Cmd( "apply-drafts", UiText.ApplyDrafts, "accept" ),
                Cmd( "discard-draft", UiText.DiscardDraft, "restore" ) ),
            Group( UiText.Book, Cmd( "toc", UiText.Contents, "outline" ), Cmd( "metadata", UiText.Metadata, "metadata" ), Cmd( "stylesheet", UiText.Stylesheet, "stylesheet" ) ) ) );
        Ribbon.Items.Add( RibbonTab( StudioRibbonTab.View,
            UiText.View,
            Group( UiText.Document,
                Menu( UiText.Presentation,
                    ( UiText.Pages, "pages" ),
                    ( UiText.Continuous, "continuous" ),
                    ( UiText.CurrentHtml, "current-html" ),
                    ( UiText.EntireEpub, "entire-epub" ),
                    ( UiText.Ruler, "ruler" ),
                    ( UiText.DocumentViewPreferences, "document-view-preferences" ),
                    ( UiText.CodeAndSplitPreferences, "source-view-preferences" ),
                    ( UiText.ResetPaperAndZoom, "reset-document-view" ) ),
                Menu( UiText.Mode, ( UiText.Edit, "mode-edit" ), ( UiText.Compare, "mode-compare" ) ),
                Cmd( "sync", UiText.SyncScrolling, "sync" ) ),
            Group( UiText.Workspace,
                Cmd( "tool-docking", UiText.DockTools, "dock" ),
                Menu( UiText.Layouts,
                    ( UiText.Edit, "layout-edit" ),
                    ( UiText.Compare, "layout-compare" ),
                    ( UiText.PDF3Way, "layout-pdf" ),
                    ( UiText.SaveCurrentLayout, "layout-save" ),
                    ( UiText.ResetCurrentLayout, "layout-reset" ) ),
                Cmd( "collapse-ribbon", UiText.CollapseRibbon, "chevron-down" ) ),
            Group( UiText.Appearance,
                Menu( UiText.Theme, ( UiText.Light, "theme-light" ), ( UiText.Dark, "theme-dark" ), ( UiText.System, "theme-system" ), ( UiText.DarkDocumentPaper, "paper-theme" ) ) ) ) );
        var host = new Grid();
        host.Children.Add( Ribbon );
        var collapse = IconCommand( "collapse-ribbon", UiText.CollapseRibbon, "chevron-down" );
        collapse.Classes.Add( "studio-ribbon-toggle" );
        host.Children.Add( new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-ribbon-quick-actions" },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                collapse,
                OutlineCommand( "save", UiText.Save, "save" ),
                Cmd( "export", UiText.ExportEPUB, "export-epub", true )
            }
        } );
        SelectRibbonTab( WorkspaceTabs.DefaultRibbon( WorkspaceState.PreviewMode( Screen ) ) );
        SetRibbonCollapsed( State.RibbonCollapsed );
        return host;
    }

    private Control BuildStyleGallery()
    {
        _styleGalleryControl = Named( "StudioStyleGallery", new ContentControl() );
        ReplaceStyleGallery( BookStyles.Defaults );
        return _styleGalleryControl;
    }

    private Menu PanelMenu() => Menu( UiText.Panels,
        ( UiText.Changes, "focus-changes" ),
        ( UiText.Book, "focus-book" ),
        ( UiText.Inspector, "focus-inspector" ),
        ( UiText.HideInspector, "hide-inspector" ),
        ( UiText.Correction, "focus-correction" ),
        ( UiText.Validation, "focus-validation" ),
        ( UiText.FindInEPUB, "focus-find" ),
        ( UiText.PDFAlignment, "focus-pdf-alignment" ),
        ( UiText.ResizeSourceColumns, "focus-source-divider" ),
        ( UiText.BalanceSourceColumns, "balance-source-columns" ),
        ( UiText.AutomaticPanelLayout, "auto-panels" ) );

    private Button IconCommand( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Content = Glyph( icon );
        button.Classes.Add( "studio-icon-command" );
        return button;
    }

    private Button OutlineCommand( string id, string label, string icon )
    {
        var button = Cmd( id, label, icon );
        button.Classes.Remove( "studio-command" );
        button.Classes.Add( "studio-outline" );
        return button;
    }

    private static Control Group( string label, params Control[] controls )
    {
        var grid = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Ribbon.GroupRows" )
        };
        var commands = Row( controls );
        commands.Classes.Add( "studio-ribbon-commands" );
        grid.Children.Add( commands );
        Place( grid, new TextBlock
        {
            Text = label,
            HorizontalAlignment = HorizontalAlignment.Center,
            Classes = { "studio-muted", "studio-ribbon-group-label" }
        }, 1 );
        return new Border
        {
            Classes = { "studio-group" },
            Child = grid
        };
    }

    private StudioRibbonTab SelectedRibbonTab => Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab tab } ? tab : WorkspaceTabs.DefaultRibbon( State.Mode );

    private void SelectRibbonTab( StudioRibbonTab tab ) => Ribbon.SelectedItem = Ribbon.Items.OfType<TabItem>().First( item => item.Tag is StudioRibbonTab candidate && candidate == tab );

    private Control RibbonTab( StudioRibbonTab tab, string name, params Control[] groups )
    {
        var content = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        var strip = Row( groups );
        strip.Classes.Add( "studio-ribbon-groups" );
        content.Children.Add( new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = strip
        } );
        Place( content, PanelMenu(), 0, 1 );
        return new TabItem
        {
            Header = name,
            Tag = tab,
            Content = content
        };
    }

    private void AttachRibbonActions()
    {
        Ribbon.SelectionChanged += ( _, _ ) =>
        {
            State.RibbonTab = SelectedRibbonTab;
            SetRibbonCollapsed( false );
        };
        Ribbon.AddHandler( PointerPressedEvent,
            ( _, e ) =>
        {
            var header = ( e.Source as Visual )?.GetSelfAndVisualAncestors().OfType<TabItem>().FirstOrDefault( t => Ribbon.Items.Contains( t ) );
            if ( header is null )
                return;
            SetRibbonCollapsed( e.ClickCount == 2 ? !State.RibbonCollapsed : false );
            if ( e.ClickCount == 2 )
            {
                e.Handled = true;
            }
        },
            RoutingStrategies.Tunnel,
            true );
        AddHandler( KeyDownEvent,
            ( _, e ) =>
        {
            if ( e.Key != Key.F1 || !e.KeyModifiers.HasFlag( KeyModifiers.Control ) && !e.KeyModifiers.HasFlag( KeyModifiers.Meta ) )
                return;
            e.Handled = true;
            SetRibbonCollapsed( !State.RibbonCollapsed );
        },
            RoutingStrategies.Tunnel,
            true );
        SetRibbonCollapsed( State.RibbonCollapsed );
    }

    private void SetRibbonCollapsed( bool collapsed )
    {
        State.RibbonCollapsed = collapsed;
        Ribbon.Classes.Set( "collapsed", collapsed );
        var label = collapsed ? UiText.ExpandRibbon : UiText.CollapseRibbon;
        foreach ( var button in ( Commands.GetValueOrDefault( "collapse-ribbon" ) ?? [] ).OfType<Button>() )
        {
            var icon = Glyph( "chevron-down" );
            if ( !collapsed )
            {
                icon.RenderTransform = new RotateTransform( 180 );
            }

            button.Content = button.Classes.Contains( "studio-ribbon-toggle" ) ? icon : Row( icon, Text( label ) );
            AutomationProperties.SetName( button, label );
            ToolTip.SetTip( button, UiText.Format( UiText.CtrlF1, label ) );
        }
    }
}
