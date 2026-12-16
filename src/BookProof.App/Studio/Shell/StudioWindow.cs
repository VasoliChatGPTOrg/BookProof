using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.ReviewEngine;
using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

/// <summary>The new native workspace. The mockup entry point has no book actions.</summary>
public sealed partial class StudioWindow : Window
{
    private readonly NavigationPanel<ChangesPanel> _navigation;
    private readonly DocumentSurface _document;
    private readonly RibbonPanel _ribbon;
    private readonly ValidationPanel _validation;
    private readonly StatusPanel _status;

    internal readonly Dictionary<string, List<Control>> Commands = new( StringComparer.Ordinal );
    private readonly NameScope _names = new();
    private readonly InspectorPanel _inspector;
    private readonly CorrectionPanel _correction;
    internal readonly Grid Shell, Body;
    internal readonly ContentControl LeftHost, DocumentHost, InspectorHost;

    internal ContentControl BottomHost => _document.Bottom;

    internal ContentControl EditorHost => _document.Editor;

    internal TabControl DocumentTabs => _document.Documents;

    internal TabControl Ribbon => _ribbon.Tabs;

    internal TextBlock ProjectLabel => _ribbon.Project;

    internal TextBlock SaveLabel => _ribbon.Save;

    internal TextBlock GlobalStatus => _status.GlobalStatus;

    internal TextBlock DocumentStatus => _status.DocumentStatus;

    internal TextBlock SourcePositionStatus => _status.SourcePositionStatus;

    internal TextBlock PositionStatus => _status.PositionStatus;

    internal Button ValidationStatus => _status.ValidationStatus;

    internal TextBlock ZoomLabel => _status.ZoomLabel;

    internal Slider ZoomSlider => _status.ZoomSlider;

    /// <summary>The live region for save, validation and change-selection results; status lines never announce.</summary>
    internal StatusAnnouncer Announcer { get; } = new();

    internal WorkspaceState State;
    internal readonly bool Mockup;
    private bool _actionsAttached;
    private readonly StudioRuntime _runtime;
    private readonly WorkspaceFiles _files;

    internal StudioOptions Options => _runtime.Options;

    internal RecentWorkspaceFiles RecentFiles => _runtime.RecentFiles;

    internal ReadingPreferences Reading => _runtime.Reading.Current;

    internal IWorkspaceStorage Storage => _runtime.Storage;

    internal IStudioChoices Choices => _runtime.Choices;

    internal IStudioDialogs Dialogs => _runtime.Dialogs;

    internal IWorkspaceClipboard ClipboardService => _runtime.ClipboardService;

    internal StudioAppearance Appearance => _runtime.Appearance;

    internal InterfaceLanguageSetting UiLanguage => _runtime.UiLanguage;

    private sealed record PreviewBook( string Title, string Heading, string Subtitle, string NextHeading, string OriginalWord, string RevisedWord, string OriginalSnippet, string RevisionSnippet, string[] Excerpts, string[] Paragraphs, string Source );

    [ JsonSerializable( typeof( PreviewBook ) ) ]
    private sealed partial class PreviewJson : JsonSerializerContext;

    private static readonly Lazy<PreviewBook> PreviewAsset = new( ReadPreviewBook );

    private static PreviewBook Preview => PreviewAsset.Value;

    private static PreviewBook ReadPreviewBook()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Preview/book.json" ) );
        return JsonSerializer.Deserialize( stream, PreviewJson.Default.PreviewBook ) ?? throw new InvalidDataException( UiText.PreviewBookDataIsMissing );
    }

    internal IExternalLinks ExternalLinks => _runtime.ExternalLinks;

    public StudioWindow( string screen = "compare", bool mockup = true, ReviewAnalysis? analysis = null )
        : this( StudioRuntime.Create( analysis ), screen, mockup )
    {
    }

    internal StudioWindow( StudioRuntime runtime, string? screen = null, bool mockup = false )
    {
        _runtime = runtime;
        _panelToggles = new( runtime.Panels.Panes.Select( pane => pane.Id ) );
        _analysis = runtime.Analysis;
        _search = runtime.Search;
        _files = runtime.Files;
        PdfRenderer = runtime.Pdf;
        _commandRouter = new( () => FileWriteInProgress ? ShellText.WaitForTheCurrentFileWriteToFinish : null, () => StudioCommandCatalog.Definitions );
        State = screen is null
            ? new()
            {
                Mode = WorkMode.Edit,
                RibbonTab = StudioRibbonTab.Home
            }
            : WorkspaceState.ForPreview( screen );
        Session = new EditingSession( workspace: State );
        Mockup = mockup;
        NameScope.SetNameScope( this, _names );
        Title = mockup ? UiText.PreviewWindowTitle : UiText.ApplicationName;
        Width = Options.Window.Width;
        Height = Options.Window.Height;
        MinWidth = Options.Window.MinimumWidth;
        MinHeight = Options.Window.MinimumHeight;
        Classes.Add( StudioClasses.Studio );
        ConfigureRibbonTitleBar();
        _navigation = new( _names, new ChangesPanel( _names, icon => Glyph( icon ), Mockup ? Preview.Excerpts : null ) );
        _document = new( _names, this );
        _ribbon = new( _names, Mockup ? Preview.Title : UiText.StartOpenBook, Mockup, BrandMark.Create(), Galleries.BuildStyles( BookStyles.Defaults ) );
        _validation = new( _names );
        _sourceDiagnostics = new( _names, row => DiagnosticNavigationTask = NavigateSourceDiagnosticAsync( row ) );
        _findPanel = new( _names, ( id, title, icon ) => Cmd( id, title, icon ), ( id, title, icon ) => IconCommand( id, title, icon ) );
        _problems = new( _names, Glyph, row => ProblemNavigationTask = NavigateProblemAsync( row ), UpdateContentCommands,
            finding => ProblemNavigationTask = NavigateAccessibilityFindingAsync( finding ) );
        _problems.SetContext( State, null );
        Shell = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Shell.Rows", this )
        };
        Shell.Children.Add( BuildRibbon() );
        _ribbonToolPanes = BuildRibbonToolPanes();
        Body = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "Shell.WorkspaceColumns", this ),
            Classes = { StudioClasses.WorkspaceBody }
        };
        LeftHost = Named( "StudioLeft", new ContentControl
        {
            Content = BuildNavigation(),
            Classes = { StudioClasses.SidePanel }
        } );
        _correction = BuildCorrection();
        _pdfAlignment = new( _names,
            Cmd( "set-anchor", UiText.SetUpdateAnchor, "page-anchor" ),
            Cmd( "remove-anchor", UiText.RemoveAnchor ),
            Cmd( "reset-anchors", UiText.ResetAnchors ),
            Cmd( "verify-pdf", UiText.VerifySelectedChange, "reviewed" ) );
        DocumentHost = Named( "StudioDocument", new ContentControl
        {
            Content = BuildDocument( screen ?? "edit" )
        } );
        _pdfInspection = new( _names,
            PdfIconButton( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
            PdfIconButton( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
            Cmd( "pdf-retry", PdfEvidenceText.RetryPage, "redo" ),
            Cmd( "open-pdf", UiText.OpenPDF, "pdf-source" ),
            Cmd( "three-way", UiText.Label3Way, "three-way" ) );
        _pdfInspection.Image.Bind( PdfReferenceImage.RegionBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        _pdfInspection.Root.PropertyChanged += ( _, e ) =>
        {
            if ( e.Property == Expander.IsExpandedProperty )
            {
                UpdatePdfInspector();
            }
        };
        _inspector = BuildInspector();
        InspectorHost = Named( "StudioInspector", new ContentControl
        {
            Content = _inspector.Root,
            Classes = { StudioClasses.SidePanel }
        } );
        _panels = new( Body, _document, LeftHost, InspectorHost, this );
        Place( Body, LeftHost, 0 );
        Place( Body, Splitter(), 0, 1 );
        Place( Body, DocumentHost, 0, 2 );
        Place( Body, Splitter(), 0, 3 );
        Place( Body, InspectorHost, 0, 4 );
        Place( Shell, Body, 1 );
        _status = new( _names,
            _runtime.StatusItems,
            Mockup,
            FindingsText.ValidationPending,
            Announcer.Region,
            // Code, Split and Design belong to each pane's own header; the status bar keeps synchronization only.
            Row( AlignmentMenu.StatusButton() ),
            WorkStatus() );
        Track( "validation", _status.ValidationStatus );
        _status.SaveState.Bind( TextBlock.TextProperty, SaveLabel.GetObservable( TextBlock.TextProperty ) );
        // AttachActions wires the click once for every tracked button, including the status bar.
        Track( "drafts", _status.Drafts );
        Track( "toggle-panel:issues", _status.Issues );
        Track( "zoom-reset", _status.ResetZoom );
        Place( Shell, _status.Root, 2 );
        Content = Shell;
        SizeChanged += ( _, _ ) => ApplyResponsiveWorkspace();
        ApplyResponsiveWorkspace();
        if ( Mockup )
        {
            PresentPreview();
        }
        else
        {
            AttachActions();
            StartRecovery();
        }
        // Registered after the close handlers that AttachActions adds, so the views are cleaned up before their work is released.
        Closed += ( _, _ ) => Dispose();
    }

    private void ArrangeGlobalStatus( double width ) => _status.Arrange( width );

    private Border BuildNavigation()
    {
        var tabs = _navigation.Tabs;
        tabs.Items.Add( new TabItem
        {
            Header = ControlsText.Changes,
            Tag = ChangesPane,
            Content = _navigation.Changes
        } );
        AttachChangeMenu();
        var tree = _navigation.Tree;
        var refresh = new MenuItem
        {
            Header = UiText.RefreshOutline,
            InputGesture = new KeyGesture( Key.F5 )
        };
        Track( "refresh-outline", refresh );
        tree.ContextMenu = new ContextMenu
        {
            Items = { refresh, new Separator() }
        };
        foreach ( var ( id, header ) in new[]
        {
            ( "file-add-document", UiText.AddDocument ),
            ( "file-rename", UiText.RenameFile ),
            ( "file-remove", UiText.RemoveFile ),
            ( "file-references", UiText.FindReferences ),
            ( "file-move-up", UiText.MoveEarlierInSpine ),
            ( "file-move-down", UiText.MoveLaterInSpine )
        } )
        {
            var item = new MenuItem
            {
                Header = header
            };
            Track( id, item );
            tree.ContextMenu.Items.Add( item );
        }
        if ( Mockup )
        {
            tree.Items.Add( PreviewTree( Preview.Title + EpubFormat.Extension,
                true,
                PreviewTree( ControlsText.Text, true, PreviewTree( "Predgovor.xhtml" ), PreviewTree( "Uvod.xhtml" ) ),
                PreviewTree( FormattingText.Styles, false, PreviewTree( UiText.BookCss ) ),
                PreviewTree( UiText.Images ),
                PreviewTree( UiText.Fonts ),
                PreviewTree( UiText.PackageOpf ) ) );
        }
        tabs.Items.Add( new TabItem
        {
            Header = ControlsText.Contents,
            Tag = BookPane,
            Content = BookNavigation( tree )
        } );
        SelectTab( tabs, WorkspaceTabs.PaneId( WorkspaceTabs.DefaultNavigator( State.Mode ) ) );
        return Surface( ToolsDocking.Frame( DockRegion.Left, tabs ) );
    }

    private static TreeViewItem PreviewTree( string header, bool expanded = false, params TreeViewItem[] children ) => new()
    {
        Header = header,
        IsExpanded = expanded,
        ItemsSource = children
    };

    /// <summary>The document area's rows after its tabs and editors: the divider above the bottom tools and the bottom tool region.</summary>
    internal const int DocumentToolDividerRow = DocumentSurface.DocumentToolDividerRow, DocumentToolRow = DocumentSurface.DocumentToolRow;

    private Grid BuildDocument( string screen )
    {
        var documents = DocumentTabs;
        if ( Mockup )
        {
            documents.Items.Add( new TabItem
            {
                Header = Row( Glyph( "document" ), Text( "Predgovor.xhtml" ), IconCommand( "close-tab", DocumentSurfacesText.CloseDocument, "close" ) )
            } );
            documents.Items.Add( new TabItem
            {
                Header = "Uvod.xhtml"
            } );
        }
        EditorHost.Content = Mockup ? PreviewDocument( screen ) : null;
        BottomHost.Content = BuildBottom();
        return _document.Root;
    }

    private Control PreviewDocument( string screen ) => screen switch
    {
        "edit" => Panes.Frame( SourcePaneKind.Revision, SideSourceCaption( BookSide.Revision ), "Kant_revision.epub", Paper( false, true ) ),
        "split" => Columns( Panes.Frame( SourcePaneKind.Code, UiText.HtmlSourceHeading, "Predgovor.xhtml", CodePreview() ), Panes.Frame( SourcePaneKind.Design, DesignSourceCaption, UiText.LinkedPreviewEditable, Paper( false, false ) ) ),
        "code" => Columns( Panes.Frame( SourcePaneKind.Original, SideSourceCaption( BookSide.Original ), "Kant_original.epub", CodePreview( true ) ), Panes.Frame( SourcePaneKind.Revision, SideSourceCaption( BookSide.Revision ), "Kant_revision.epub", CodePreview() ) ),
        "pdf" => Columns( Panes.Frame( SourcePaneKind.Pdf, PdfSourceCaption, "Kant_scan.pdf", PdfPreview() ),
            Panes.Frame( SourcePaneKind.Original, DocumentSurfacesText.OriginalEpubSourceHeader, "Kant_original.epub", Paper( true, false ) ),
            Panes.Frame( SourcePaneKind.Revision, UiText.RevisedEpubSourceHeader, "Kant_revision.epub", Paper( false, false ) ) ),
        _ => Columns( Panes.Frame( SourcePaneKind.Original, SideSourceCaption( BookSide.Original ), "Kant_original.epub", Paper( true, false ) ),
            Panes.Frame( SourcePaneKind.Revision, SideSourceCaption( BookSide.Revision ), "Kant_revision.epub", Paper( false, false ) ) )
    };

    private InspectorPanel BuildInspector() => new( _names,
        ParagraphFormattingFields,
        [
            ( UiText.ChangeParagraphTag, ParagraphTagChoice() ),
            ( ControlsText.Language, ParagraphLanguageField() )
        ],
        [
            Labeled( UiText.SelectedTextFont,
                new Grid
            {
                ColumnDefinitions = new( "*,Auto" ),
                Classes = { StudioClasses.InspectorFont },
                Children =
                {
                    FontControls.FontFamilyChoice( "StudioInspectorFontFamily" ), At( FontControls.FontSizeChoice( "StudioInspectorFontSize" ), 0, 1 )
                }
            } ),
            Cmd( StyleCommands.Modify, FormattingText.ModifyStyle, "stylesheet" ),
            Cmd( ParagraphPropertyWorkflows.PropertiesCommand, FormattingText.DirectParagraphFormatting, "settings" ),
            Row( InlineFormattingControls(), CharacterColorControls() ),
            ListEditingControls(),
            TableEditingControls(),
            Row( IconCommand( "align-left", ControlsText.AlignLeft, "align-left" ), IconCommand( "align-center", ControlsText.AlignCenter, "align-center" ),
                IconCommand( "justify", DocumentSurfacesText.Justify, "justify" ), ParagraphLayoutControls() )
        ],
        Cmd( "replace-resource", UiText.ReplaceResourceCommand, "replace" ),
        Cmd( "stylesheet", UiText.OpenStylesheet, "stylesheet" ),
        _validation.Inspector,
        _pdfInspection.Root,
        PrintSettings.Root );

    private TabControl BuildBottom()
    {
        var tabs = _document.Tools;
        tabs.Items.Add( _correction.Tab );
        tabs.Items.Add( new TabItem
        {
            Header = ControlsText.Validation,
            Tag = ValidationPane,
            Content = Named( "StudioValidationScroll",
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new StackPanel
                    {
                        Children = { _validation.Scope, _sourceDiagnostics.Content, _problems }
                    }
                } )
        } );
        tabs.Items.Add( new TabItem
        {
            Header = ShellText.FindInEPUB,
            Tag = FindPane,
            Content = _findPanel
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.PDFAlignment,
            Tag = PdfAlignmentPane,
            Content = _pdfAlignment.Root
        } );
        SelectTab( tabs, WorkspaceTabs.PaneId( WorkspaceTabs.DefaultBottom( State.Mode ) ) );
        return tabs;
    }

    private static ScrollViewer Paper( bool original, bool entire )
    {
        var text = new StackPanel
        {
            Classes = { StudioClasses.PreviewText }
        };
        text.Children.Add( new TextBlock
        {
            Text = Preview.Heading,
            Classes = { StudioClasses.PreviewHeading },
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif
        } );
        text.Children.Add( new TextBlock
        {
            Text = Preview.Subtitle,
            Classes = { StudioClasses.PreviewSubtitle },
            FontStyle = FontStyle.Italic,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif
        } );
        foreach ( var paragraph in Preview.Paragraphs )
        {
            text.Children.Add( PreviewParagraph( original ? paragraph.Replace( Preview.RevisedWord, Preview.OriginalWord ) : paragraph ) );
        }
        if ( entire )
        {
            AddNextChapterPreview( text );
        }
        return new ScrollViewer
        {
            Content = new Border
            {
                Classes = { StudioClasses.Paper, StudioClasses.PreviewPaper },
                Child = text
            }
        };
    }

    private static void AddNextChapterPreview( StackPanel text )
    {
        text.Children.Add( Text( UiText.Format( UiText.PreviewChapterBoundary, "Text/Uvod.xhtml" ), StudioClasses.Muted ) );
        text.Children.Add( new TextBlock
        {
            Text = Preview.NextHeading,
            FontFamily = Serif,
            Classes = { StudioClasses.PreviewHeading },
            FontWeight = FontWeight.Bold
        } );
        foreach ( var paragraph in Preview.Paragraphs.Take( 3 ) )
        {
            text.Children.Add( PreviewParagraph( paragraph ) );
        }
    }

    private static SelectableTextBlock PreviewParagraph( string paragraph ) => new()
    {
        Text = paragraph,
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.PreviewParagraph },
        FontFamily = Serif
    };

    private static TextBox CodePreview( bool original = false ) => new()
    {
        Text = original ? Preview.Source.Replace( Preview.RevisedWord, Preview.OriginalWord ) : Preview.Source,
        IsReadOnly = true,
        AcceptsReturn = true,
        AcceptsTab = true,
        FontFamily = Mono,
        Classes = { StudioClasses.PreviewCode },
        TextWrapping = TextWrapping.NoWrap
    };

    private Grid PdfPreview() => new()
    {
        RowDefinitions = StudioLayout.Rows( "Preview.Pdf.Rows" ),
        Children =
        {
            Row( Cmd( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
                Text( "7 / 286" ),
                Cmd( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
                Choice( UiText.PDFZoom, ControlsText.FitWidth, "100%", "150%" ) ),
            At( new Border
            {
                Classes = { StudioClasses.Scan, StudioClasses.PreviewScan },
                Child = Paper( false, false )
            }, 1 )
        }
    };

    internal T Named<T>( string name, T control ) where T : Control => RegisterControl( _names, name, control );

    private Button EditorModeButton( string id, string label )
    {
        var button = Cmd( id, label );
        button.Classes.Add( StudioClasses.EditorMode );
        return button;
    }

    internal Button Cmd( string id, string label, string? icon = null, bool primary = false, bool checkable = false )
    {
        var button = checkable ? new ToggleButton() : new Button();
        button.Tag = id;
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Classes.Add( StudioClasses.CommandSurface );
        button.Classes.Add( primary ? StudioClasses.Primary : StudioClasses.Command );
        var tone = StudioCommandCatalog.ToneOf( id ) switch
        {
            CommandTone.Accent => StudioClasses.AccentCommand,
            CommandTone.Success => StudioClasses.SuccessCommand,
            CommandTone.Danger => StudioClasses.DangerCommand,
            _ => null
        };
        if ( tone is not null )
        {
            button.Classes.Add( tone );
        }

        button.Content = icon is null ? Text( label ) : Row( Glyph( icon ), Text( label ) );
        Describe( button, label );
        ToolTip.SetTip( button, CommandTip( id, label ) );
        Track( id, button );
        if ( !_actionsAttached )
            return button;
        CommandPlacements.Attach( id, button, StartCommand );
        Views.Register( () => Commands[ id ].Remove( button ) );
        return button;
    }

    /// <summary>A command's tooltip: its name and, where it has one, the shortcut that runs it.</summary>
    private static string CommandTip( string id, string label ) =>
        StudioCommandCatalog.Definitions.FirstOrDefault( definition => definition.Id == id )?.Shortcut?.ToString() is { Length: > 0 } shortcut
            ? UiText.Format( UiText.CommandTipWithShortcut, label, shortcut )
            : label;

    private void Track( string id, Control control )
    {
        if ( !Commands.TryGetValue( id, out var list ) )
        {
            Commands[ id ] = list = [];
        }

        list.Add( control );
        if ( _panelToggles.Absent.Contains( id ) )
        {
            control.IsEnabled = false;
            ToolTip.SetTip( control, UiText.PanelNotInstalled );
        }
    }
}
