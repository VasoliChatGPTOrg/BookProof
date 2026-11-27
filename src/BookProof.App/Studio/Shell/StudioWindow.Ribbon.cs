using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private ContentControl _styleGalleryControl = null!;
    private TextBlock _applicationName = null!;
    private Button[] _compactingActions = [];

    private Control BuildRibbon()
    {
        Ribbon = Named( "StudioRibbon", new TabControl
        {
            Classes = { "studio-ribbon" }
        } );
        foreach ( var tab in new[]
        {
            FileRibbonTab(), HomeRibbonTab(), StylesRibbonTab(), InsertRibbonTab(), EpubRibbonTab(), CompareRibbonTab(), ViewRibbonTab()
        } )
        {
            Ribbon.Items.Add( tab );
        }

        ( string Part, Control Content )[] chrome = [
            ( "PART_RibbonIdentity", RibbonIdentity() ),
            ( "PART_RibbonDocument", RibbonDocumentTitle() ),
            ( "PART_RibbonActions", RibbonActions() ) ];
        Ribbon.TemplateApplied += ( _, e ) => PlaceRibbonChrome( e.NameScope, chrome );
        // An items control remembers its last focused descendant as the place where Tab enters it again; Tab would then skip
        // the ribbon tabs, the window chrome and every command before that one. Tab always enters at the selected ribbon tab.
        Ribbon.AddHandler( GotFocusEvent,
            ( _, _ ) => KeyboardNavigation.SetTabOnceActiveElement( Ribbon, Ribbon.ContainerFromIndex( Ribbon.SelectedIndex ) ),
            RoutingStrategies.Bubble,
            true );
        SelectRibbonTab( State.RibbonTab );
        SetRibbonCollapsed( State.RibbonCollapsed );
        return Ribbon;
    }

    /// <summary>
    /// The ribbon's tab row carries the window's chrome: the application identity before the tabs, then the book title and save
    /// state, then the command actions. A re-applied template takes the same controls from the presenters of the previous one.
    /// </summary>
    private static void PlaceRibbonChrome( INameScope parts, IEnumerable<( string Part, Control Content )> chrome )
    {
        foreach ( var ( part, content ) in chrome )
        {
            if ( content.Parent is ContentPresenter previous )
            {
                previous.Content = null;
            }

            if ( parts.Find<ContentPresenter>( part ) is { } presenter )
            {
                presenter.Content = content;
            }
        }
    }

    /// <summary>Command search, settings, ribbon collapse, Save and Export stay reachable at the end of the tab row.</summary>
    private StackPanel RibbonActions()
    {
        var search = OutlineCommand( "search-everywhere", UiText.SearchEverywhere, "search" );
        search.Classes.Add( "studio-command-search" );
        search.HorizontalContentAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip( search, UiText.Format( UiText.SearchEverywhereWithShortcuts, ShortcutConvention.Current.CommandSearchShortcuts ) );
        var collapse = IconCommand( "collapse-ribbon", UiText.CollapseRibbon, "chevron-down" );
        collapse.Classes.Add( "studio-ribbon-toggle" );
        var save = OutlineCommand( "save", UiText.Save, "save" );
        var export = Cmd( "export", UiText.ExportEPUB, "export-epub", true );
        // Narrow windows keep these commands but show only their icons; their accessible names keep the labels.
        _compactingActions = [ search, save, export ];
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { "studio-ribbon-quick-actions" },
            Children =
            {
                search, SettingsCommand(), collapse, save, export
            }
        };
    }

    private Control FileRibbonTab() => RibbonTab( StudioRibbonTab.File,
        UiText.File,
        Group( UiText.Book, Cmd( "open-revision", UiText.OpenEpub, "open", true ) ),
        Group( UiText.Project, Cmd( "open-project", UiText.OpenProject, "folder" ), Cmd( "save", UiText.Save, "save" ), Cmd( "export", UiText.ExportEPUB, "export-epub", true ) ) );

    private Control HomeRibbonTab() => RibbonTab( StudioRibbonTab.Home,
        UiText.Home,
        Group( UiText.History, IconCommand( "undo", UiText.Undo, "undo" ), IconCommand( "redo", UiText.Redo, "redo" ), IconCommand( "history", UiText.History, "history" ) ),
        Group( UiText.Clipboard,
            Cmd( "paste", UiText.Paste, "paste" ),
            new StackPanel
            {
                Classes = { "studio-clipboard-actions" },
                Children =
                {
                    IconCommand( "cut", UiText.Cut, "cut" ), IconCommand( "copy", UiText.Copy, "copy" )
                }
            } ),
        Group( UiText.Font,
            new StackPanel
            {
                Classes = { "studio-ribbon-stack" },
                Children =
                {
                    Row( FontFamilyChoice( "StudioFontFamily" ), FontSizeChoice( "StudioFontSize" ) ), Row( InlineFormattingControls(), CharacterColorControls() )
                }
            } ),
        Group( UiText.Paragraph,
            new StackPanel
            {
                Classes = { "studio-ribbon-stack" },
                Children =
                {
                    Row( IconCommand( "align-left", UiText.AlignLeft, "align-left" ),
                        IconCommand( "align-center", UiText.Center, "align-center" ),
                        IconCommand( "justify", UiText.Justify, "justify" ),
                        IconCommand( DirectParagraphCommand, UiText.DirectParagraphFormatting, "settings" ) ),
                    Row( ListEditingControls(), ParagraphLayoutControls() )
                }
            } ),
        Group( UiText.TypographyGroup, TypographyControls() ) );

    private Control StylesRibbonTab() => RibbonTab( StudioRibbonTab.Styles,
        UiText.Styles,
        Group( UiText.ApplyStyle, BuildStyleGallery() ),
        Group( UiText.ManageStyles,
            Menu( UiText.ManageStyles,
                ( UiText.CreateNamedStyle, NewStyleCommand ),
                ( UiText.ModifyNamedStyle, ModifyStyleCommand ),
                ( UiText.DuplicateStyle, DuplicateStyleCommand ),
                ( UiText.DeleteStyle, DeleteStyleCommand ),
                ( UiText.UpdateStyleFromSelection, UpdateStyleCommand ),
                ( UiText.Stylesheet, "stylesheet" ) ) ),
        Group( UiText.BookThemes, Cmd( BookThemesCommand, UiText.BookThemes, "stylesheet" ) ) );

    private Control InsertRibbonTab() => RibbonTab( StudioRibbonTab.Insert,
        UiText.Insert,
        Group( UiText.Content,
            Cmd( "insert-link", UiText.Link, "link" ),
            Cmd( "insert-image", UiText.Image, "image" ),
            Cmd( "insert-table", UiText.Table, "table" ),
            Cmd( "insert-footnote", UiText.Footnote, "footnote" ),
            Cmd( "insert-page", UiText.PageMarker, "page-anchor" ) ) );

    private Control EpubRibbonTab() => RibbonTab( StudioRibbonTab.Epub,
        UiText.EPUB,
        Group( UiText.Source,
            Cmd( "format-source", UiText.FormatSource, "format-source" ),
            Cmd( "clean-html", UiText.CleanHTML, "clean-html" ),
            Cmd( "apply-drafts", UiText.ApplyDrafts, "accept" ),
            Cmd( "drafts", UiText.PendingDrafts, "document" ),
            Cmd( "discard-draft", UiText.DiscardDraft, "restore" ) ),
        Group( UiText.Book, Cmd( "toc", UiText.Contents, "outline" ), Cmd( "metadata", UiText.Metadata, "metadata" ), Cmd( "stylesheet", UiText.Stylesheet, "stylesheet" ) ),
        Group( UiText.Proofing,
            Cmd( "validation", UiText.Validation, "validation" ),
            Cmd( "validation-profile", UiText.ValidationProfileCommand, "settings" ),
            Cmd( "report", UiText.ReportJSON, "report" ),
            LanguageMenu() ) );

    private Control CompareRibbonTab() => RibbonTab( StudioRibbonTab.Compare,
        UiText.Compare,
        Group( UiText.Sources, Cmd( "open-original", UiText.Original, "open" ), Cmd( "open-revision", UiText.Revision, "document" ), Cmd( "open-pdf", UiText.PDFSource, "pdf-source" ) ),
        Group( UiText.Comparison,
            Cmd( "two-way", UiText.Label2Way, "compare" ),
            Cmd( "three-way", UiText.Label3Way, "three-way" ),
            CompareOptionsMenu() ),
        Group( UiText.Changes, IconCommand( "previous", UiText.Previous, "previous" ), IconCommand( "next", UiText.Next, "next" ) ),
        Group( UiText.Review,
            Cmd( "accept", UiText.AcceptRevision, "accept" ),
            Cmd( "restore", UiText.RestoreOriginal, "restore" ),
            Cmd( "reviewed", UiText.MarkReviewed, "reviewed" ),
            Menu( UiText.BatchReview, ( UiText.AcceptVisibleInFile, "accept-file" ), ( UiText.AcceptVisibleQueue, "accept-visible" ) ) ),
        Group( UiText.Workspace, Cmd( "sync", UiText.SyncScrolling, "sync" ), Cmd( "mode-edit", UiText.ReturnToEditor, "edit" ) ) );

    private Control ViewRibbonTab() => RibbonTab( StudioRibbonTab.View,
        UiText.View,
        Group( UiText.Document,
            Cmd( "focus-find", UiText.FindInEPUB, "search" ),
            Menu( UiText.Presentation,
                ( UiText.Pages, "pages" ),
                ( UiText.Continuous, "continuous" ),
                ( UiText.PageBreaksZigzag, "page-breaks-zigzag" ),
                ( UiText.PageBreaksLine, "page-breaks-line" ),
                ( UiText.PageBreaksHidden, "page-breaks-hidden" ),
                ( UiText.CurrentHtml, "current-html" ),
                ( UiText.EntireEpub, "entire-epub" ),
                ( UiText.Ruler, "ruler" ),
                ( UiText.FormattingMarks, "formatting-marks" ),
                ( UiText.Whitespace, "whitespace" ),
                ( UiText.DocumentViewPreferences, "document-view-preferences" ),
                ( UiText.CodeAndSplitPreferences, "source-view-preferences" ),
                ( UiText.ResetPaperAndZoom, "reset-document-view" ) ) ),
        Group( UiText.Panels, PanelToggleControls() ),
        Group( UiText.Workspace,
            Cmd( "tool-docking", UiText.DockTools, "dock" ),
            Menu( UiText.Layouts,
                ( UiText.Edit, "layout-edit" ),
                ( UiText.Compare, "layout-compare" ),
                ( UiText.PDF3Way, "layout-pdf" ),
                ( UiText.SaveCurrentLayout, "layout-save" ),
                ( UiText.ResetCurrentLayout, "layout-reset" ),
                ( UiText.AutomaticPanelLayout, "auto-panels" ),
                ( UiText.ResizeSourceColumns, "focus-source-divider" ),
                ( UiText.BalanceSourceColumns, "balance-source-columns" ) ),
            Cmd( "collapse-ribbon", UiText.CollapseRibbon, "chevron-down" ) ),
        Group( UiText.Appearance,
            Menu( UiText.Theme, ( UiText.Light, "theme-light" ), ( UiText.Dark, "theme-dark" ), ( UiText.System, "theme-system" ), ( UiText.DarkDocumentPaper, "paper-theme" ) ),
            Menu( UiText.InterfaceLanguageTitle, ( UiText.System, "interface-language-system" ), ( UiText.EnglishLanguageName, "interface-language-english" ), ( UiText.SerbianLanguageName, "interface-language-serbian" ) ) ) );

    private Control BuildStyleGallery()
    {
        _styleGalleryControl = Named( "StudioStyleGallery", new ContentControl() );
        ReplaceStyleGallery( BookStyles.Defaults );
        return _styleGalleryControl;
    }

    private Button IconCommand( string id, string label, string icon, string surface = "studio-icon-command" )
    {
        var button = Cmd( id, label, icon );
        button.Content = Glyph( icon );
        button.Classes.Add( surface );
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

    private StudioRibbonTab SelectedRibbonTab => SelectedTab( Ribbon, WorkspaceTabs.DefaultRibbon( State.Mode ) );

    private void SelectRibbonTab( StudioRibbonTab tab ) => SelectTab( Ribbon, tab );

    private static TabItem RibbonTab( StudioRibbonTab tab, string name, params Control[] groups )
    {
        var strip = Row( groups );
        strip.Classes.Add( "studio-ribbon-groups" );
        return new TabItem
        {
            Header = name,
            Tag = tab,
            Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = strip
            }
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
            if ( e.Key != Key.F1 || !ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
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
            ToolTip.SetTip( button, UiText.Format( UiText.CommandWithShortcut, label, ShortcutConvention.Current.Describe( Key.F1, ShortcutKeys.Command ) ) );
        }
    }
}
