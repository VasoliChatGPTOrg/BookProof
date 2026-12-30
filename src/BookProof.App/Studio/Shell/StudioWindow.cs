using Vipl.BookProof.Formatting.Localization;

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
    internal readonly Grid Shell, Body;
    internal readonly ContentControl LeftHost, DocumentHost, InspectorHost;

    internal ContentControl BottomHost => _document.Bottom;

    internal ContentControl EditorHost => _document.Editor;

    internal TabControl BookTabs => _document.Books;

    internal TabControl DocumentTabs => BooksOnly ? BookTabs : _document.Documents;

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

    internal IExternalLinks ExternalLinks => _runtime.ExternalLinks;

    internal StudioWindow( StudioRuntime runtime, string? screen = null, bool mockup = false )
    {
        _runtime = runtime;
        _panelToggles = new( runtime.Panels.Panes.Select( pane => pane.Id ) );
        _analysis = runtime.Analysis;
        _search = runtime.Search;
        _files = runtime.Files;
        _commandRouter = new( () => FileWriteInProgress ? ShellText.WaitForTheCurrentFileWriteToFinish : null, () => StudioCommandCatalog.Definitions );
        State = screen is null ? StartingState() : WorkspaceState.ForPreview( screen );
        Session = new EditingSession( workspace: State );
        Mockup = mockup;
        NameScope.SetNameScope( this, _names );
        ConfigureWindow();
        ConfigureRibbonTitleBar();
        _navigation = new( _names, new ChangesPanel( _names, icon => Glyph( icon ) ) );
        _document = new( _names, this );
        _ribbon = new( _names, UiText.StartOpenBook, BrandMark.Create(), DefaultStyleGallery() );
        _validation = new( _names );
        _sourceDiagnostics = new( _names, row => Activity.Track( Navigator.OpenAsync( row ) ) );
        _findPanel = new( _names, ( id, title, icon ) => Cmd( id, title, icon ), ( id, title, icon ) => IconCommand( id, title, icon ) );
        _problems = new( _names, Glyph, row => ProblemNavigationTask = NavigateProblemAsync( row ), UpdateContentCommands,
            finding => ProblemNavigationTask = ProblemNavigation.NavigateAsync( finding ) );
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
        LeftHost = SidePanel( "StudioLeft", BuildNavigation() );
        DocumentHost = Named( "StudioDocument", new ContentControl
        {
            Content = BuildDocument()
        } );
        _inspector = BuildInspector();
        InspectorHost = SidePanel( "StudioInspector", _inspector.Root );
        _panels = new( Body, _document, LeftHost, InspectorHost, this );
        ArrangeBody();
        Place( Shell, Body, 1 );
        _status = BuildStatus();
        Place( Shell, _status.Root, 2 );
        Content = Shell;
        SizeChanged += ( _, _ ) => ApplyResponsiveWorkspace();
        ApplyResponsiveWorkspace();
        if ( Mockup )
        {
            PresentPreview( screen ?? "edit" );
        }
        else
        {
            AttachActions();
            _recovery = StartRecovery();
        }
        // Registered after the close handlers that AttachActions adds, so the views are cleaned up before their work is released.
        Closed += ( _, _ ) => Dispose();
    }

    private static WorkspaceState StartingState() => new()
    {
        Mode = WorkMode.Edit,
        RibbonTab = StudioRibbonTab.Home
    };

    private void ConfigureWindow()
    {
        Title = UiText.ApplicationName;
        Width = Options.Window.Width;
        Height = Options.Window.Height;
        MinWidth = Options.Window.MinimumWidth;
        MinHeight = Options.Window.MinimumHeight;
        Classes.Add( StudioClasses.Studio );
    }

    private ContentControl SidePanel( string name, Control content ) => Named( name, new ContentControl
    {
        Content = content,
        Classes = { StudioClasses.SidePanel }
    } );

    private void ArrangeBody()
    {
        Place( Body, LeftHost, 0 );
        Place( Body, Splitter(), 0, 1 );
        Place( Body, DocumentHost, 0, 2 );
        Place( Body, Splitter(), 0, 3 );
        Place( Body, InspectorHost, 0, 4 );
    }

    private Border BuildNavigation()
    {
        var tabs = _navigation.Tabs;
        AttachChangeMenu();
        var tree = _navigation.Tree;
        tree.ContextMenu = ContextMenuCommands.Explorer( StudioCommandCatalog.Definitions, EpubFileCommands.ExplorerMenu(), Track );
        WorkspaceToolTabs.Navigator( tabs, State.Mode, _navigation.Changes.Root, BookNavigation( tree ) );
        return Surface( ToolsDocking.Frame( DockRegion.Left, tabs ) );
    }

    /// <summary>The document area's rows after its tabs and editors: the divider above the bottom tools and the bottom tool region.</summary>
    internal const int DocumentToolDividerRow = DocumentSurface.DocumentToolDividerRow, DocumentToolRow = DocumentSurface.DocumentToolRow;

    private Grid BuildDocument()
    {
        BottomHost.Content = BuildBottom();
        return _document.Root;
    }

    private InspectorPanel BuildInspector() => new( _names,
        BookStyles.Defaults,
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
            WrappingRow( [ .. InlineFormattingControls(), TextColorMenu(), HighlightMenu() ] ),
            ListEditingControls(),
            TableEditingControls(),
            WrappingRow( IconCommand( "align-left", ControlsText.AlignLeft, "align-left" ),
                IconCommand( "align-center", ControlsText.AlignCenter, "align-center" ),
                IconCommand( "justify", DocumentSurfacesText.Justify, "justify" ),
                IconCommand( "align-right", ControlsText.AlignRight, "align-right" ),
                LineSpacingMenu(),
                HeadingMenu() )
        ],
        Cmd( "replace-resource", UiText.ReplaceResourceCommand, "replace" ),
        Cmd( "stylesheet", UiText.OpenStylesheet, "stylesheet" ),
        _validation.Inspector,
        PdfPages.Inspector.Root,
        PrintSettings.Root );

    private TabControl BuildBottom()
    {
        var tabs = _document.Tools;
        var validation = WorkspaceToolTabs.Validation( _names, _validation.Scope, _sourceDiagnostics.Content, _problems );
        WorkspaceToolTabs.Bottom( tabs, State.Mode, ReviewActions.Correction.Tab, validation, _findPanel, UiText.PDFAlignment, PdfPages.Alignment.Root );
        return tabs;
    }

    private T Named<T>( string name, T control ) where T : Control => RegisterControl( _names, name, control );

    private Button EditorModeButton( string id, string label )
    {
        var button = Cmd( id, label );
        button.Classes.Add( StudioClasses.EditorMode );
        return button;
    }

    private CommandControls Buttons => field ??= new( Commands, StudioCommandCatalog.Find, _panelToggles.Absent, UiText.PanelNotInstalled,
        () => _actionsAttached, ( id, control ) => PlacedCommands.Attach( id, control, StartCommand ), Views.Register );

    internal Button Cmd( string id, string label, string? icon = null, bool primary = false, bool checkable = false ) =>
        Buttons.Create( id, label, icon, primary, checkable );

    private static string CommandTip( string id, string label ) => CommandControls.Tip( StudioCommandCatalog.Find( id ), label );

    private void Track( string id, Control control ) => Buttons.Track( id, control );
}
