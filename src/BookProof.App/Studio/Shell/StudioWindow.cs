using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Styling;
using System.Text.Json;
using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

/// <summary>The new native workspace. The mockup entry point has no book actions.</summary>
public sealed partial class StudioWindow : Window
{
    private readonly NavigationPanel _navigation;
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
    internal bool Mockup;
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

    private static readonly Lazy<PreviewBook> PreviewAsset = new( ReadPreviewBook );

    private static PreviewBook Preview => PreviewAsset.Value;

    private static PreviewBook ReadPreviewBook()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Preview/book.json" ) );
        return JsonSerializer.Deserialize<PreviewBook>( stream ) ?? throw new InvalidDataException( UiText.PreviewBookDataIsMissing );
    }

    public StudioWindow( string screen = "compare", bool mockup = true, ReviewAnalysis? analysis = null )
        : this( StudioRuntime.Create( analysis ), screen, mockup )
    {
    }

    internal StudioWindow( StudioRuntime runtime, string? screen = null, bool mockup = false )
    {
        _runtime = runtime;
        _analysis = runtime.Analysis;
        _search = runtime.Search;
        _files = runtime.Files;
        PdfRenderer = runtime.Pdf;
        _commandRouter = new( () => FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish : null );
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
        Classes.Add( "studio" );
        ConfigureRibbonTitleBar();
        _navigation = new( _names, icon => Glyph( icon ), Mockup ? Preview.Excerpts : null );
        _document = new( _names );
        _ribbon = new( _names, Mockup ? Preview.Title : UiText.StartOpenBook, Mockup, StyleGallery( BookStyles.Defaults ) );
        _validation = new( _names );
        _findPanel = new( _names, ( id, title, icon ) => Cmd( id, title, icon ), ( id, title, icon ) => IconCommand( id, title, icon ) );
        _problems = new( _names, Glyph, row => ProblemNavigationTask = NavigateProblemAsync( row ) );
        Shell = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Shell.Rows" )
        };
        Shell.Children.Add( BuildRibbon() );
        _ribbonToolPanes = BuildRibbonToolPanes();
        Body = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "Shell.WorkspaceColumns" ),
            Classes = { "studio-workspace-body" }
        };
        _navigatorPanelWidth = Body.ColumnDefinitions[ 0 ].Width;
        _inspectorPanelWidth = Body.ColumnDefinitions[ 4 ].Width;
        LeftHost = Named( "StudioLeft", new ContentControl
        {
            Content = BuildNavigation(),
            Classes = { "studio-side-panel" }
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
            PdfIconButton( "pdf-previous", UiText.PreviousPDFPage, "previous" ),
            PdfIconButton( "pdf-next", UiText.NextPDFPage, "next" ),
            Cmd( "pdf-retry", UiText.RetryPage, "redo" ),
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
            Classes = { "studio-side-panel" }
        } );
        Place( Body, LeftHost, 0, 0 );
        Place( Body, Splitter(), 0, 1 );
        Place( Body, DocumentHost, 0, 2 );
        Place( Body, Splitter(), 0, 3 );
        Place( Body, InspectorHost, 0, 4 );
        Place( Shell, Body, 1 );
        _status = new( _names,
            Mockup,
            Announcer.Region,
            // Code, Split and Design belong to each pane's own header; the status bar keeps synchronization only.
            Row( SyncControl() ),
            WorkStatus() );
        Track( "validation", _status.ValidationStatus );
        _status.SaveState.Bind( TextBlock.TextProperty, SaveLabel.GetObservable( TextBlock.TextProperty ) );
        foreach ( var ( id, segment ) in new[]
        {
            ( "drafts", _status.Drafts ), ( "toggle-panel:issues", _status.Issues )
        } )
        {
            Track( id, segment );
            segment.Click += async ( _, _ ) => await ExecuteAsync( id );
        }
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
        Closed += ( _, _ ) =>
        {
            _draftReviewRefresh.Dispose();
            _liveProofing.Dispose();
            Announcer.Dispose();
            if ( !_handedOver )
            {
                _runtime.Dispose();
            }
        };
    }

    private void ArrangeGlobalStatus( double width ) => _status.Arrange( width );

    private Control BuildNavigation()
    {
        var tabs = _navigation.Tabs;
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Changes,
            Tag = ChangesPane,
            Content = _navigation.Changes
        } );
        AttachChangeMenu();
        var tree = _navigation.Tree;
        var refresh = new MenuItem
        {
            Header = UiText.RefreshOutline,
            InputGesture = new Avalonia.Input.KeyGesture( Avalonia.Input.Key.F5 )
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
                PreviewTree( UiText.Text, true, PreviewTree( "Predgovor.xhtml" ), PreviewTree( "Uvod.xhtml" ) ),
                PreviewTree( UiText.Styles, false, PreviewTree( UiText.BookCss ) ),
                PreviewTree( UiText.Images ),
                PreviewTree( UiText.Fonts ),
                PreviewTree( UiText.PackageOpf ) ) );
        }
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Contents,
            Tag = BookPane,
            Content = BookNavigation( tree )
        } );
        SelectTab( tabs, WorkspaceTabs.PaneId( WorkspaceTabs.DefaultNavigator( State.Mode ) ) );
        return Surface( DockRegionFrame( DockRegion.Left, tabs ) );
    }

    private static TreeViewItem PreviewTree( string header, bool expanded = false, params TreeViewItem[] children ) => new()
    {
        Header = header,
        IsExpanded = expanded,
        ItemsSource = children
    };

    /// <summary>The document area's rows after its tabs and editors: the divider above the bottom tools and the bottom tool region.</summary>
    internal const int DocumentToolDividerRow = 2, DocumentToolRow = 3;

    private Control BuildDocument( string screen )
    {
        var documents = DocumentTabs;
        if ( Mockup )
        {
            documents.Items.Add( new TabItem
            {
                Header = Row( Glyph( "document" ), Text( "Predgovor.xhtml" ), IconCommand( "close-tab", UiText.CloseDocument, "close" ) )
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
        "edit" => SourcePane( SourcePaneKind.Revision, SideSourceCaption( BookSide.Revision ), "Kant_revision.epub", Paper( false, true ) ),
        "split" => Columns( SourcePane( SourcePaneKind.Code, UiText.HtmlSourceHeading, "Predgovor.xhtml", CodePreview() ), SourcePane( SourcePaneKind.Design, DesignSourceCaption, UiText.LinkedPreviewEditable, Paper( false, false ) ) ),
        "code" => Columns( SourcePane( SourcePaneKind.Original, SideSourceCaption( BookSide.Original ), "Kant_original.epub", CodePreview( true ) ), SourcePane( SourcePaneKind.Revision, SideSourceCaption( BookSide.Revision ), "Kant_revision.epub", CodePreview() ) ),
        "pdf" => Columns( SourcePane( SourcePaneKind.Pdf, PdfSourceCaption, "Kant_scan.pdf", PdfPreview() ),
            SourcePane( SourcePaneKind.Original, UiText.OriginalEpubSourceHeader, "Kant_original.epub", Paper( true, false ) ),
            SourcePane( SourcePaneKind.Revision, UiText.RevisedEpubSourceHeader, "Kant_revision.epub", Paper( false, false ) ) ),
        _ => Columns( SourcePane( SourcePaneKind.Original, SideSourceCaption( BookSide.Original ), "Kant_original.epub", Paper( true, false ) ),
            SourcePane( SourcePaneKind.Revision, SideSourceCaption( BookSide.Revision ), "Kant_revision.epub", Paper( false, false ) ) )
    };

    private InspectorPanel BuildInspector() => new( _names,
        ParagraphFormattingFields,
        [
            ( UiText.ChangeParagraphTag, ParagraphTagChoice() ),
            ( UiText.Language, ParagraphLanguageField() )
        ],
        [
            Labeled( UiText.SelectedTextFont,
                new Grid
            {
                ColumnDefinitions = new( "*,Auto" ),
                Classes = { "studio-inspector-font" },
                Children =
                {
                    FontFamilyChoice( "StudioInspectorFontFamily" ), At( FontSizeChoice( "StudioInspectorFontSize" ), 0, 1 )
                }
            } ),
            Cmd( ModifyStyleCommand, UiText.ModifyStyle, "stylesheet" ),
            Cmd( DirectParagraphCommand, UiText.DirectParagraphFormatting, "settings" ),
            Row( InlineFormattingControls(), CharacterColorControls() ),
            ListEditingControls(),
            TableEditingControls(),
            Row( IconCommand( "align-left", UiText.AlignLeft, "align-left" ), IconCommand( "align-center", UiText.AlignCenter, "align-center" ),
                IconCommand( "justify", UiText.Justify, "justify" ), ParagraphLayoutControls() )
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
        var problems = _problems;
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Validation,
            Tag = ValidationPane,
            Content = Named( "StudioValidationScroll",
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new StackPanel
                    {
                        Children = { _validation.Scope, BuildSourceDiagnostics(), problems }
                    }
                } )
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.FindInEPUB,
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

    private Control Paper( bool original, bool entire )
    {
        var text = new StackPanel
        {
            Classes = { "studio-preview-text" }
        };
        text.Children.Add( new TextBlock
        {
            Text = Preview.Heading,
            Classes = { "studio-preview-heading" },
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif
        } );
        text.Children.Add( new TextBlock
        {
            Text = Preview.Subtitle,
            Classes = { "studio-preview-subtitle" },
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
            text.Children.Add( Text( UiText.Format( UiText.PreviewChapterBoundary, "Text/Uvod.xhtml" ), "muted" ) );
            text.Children.Add( new TextBlock
            {
                Text = Preview.NextHeading,
                FontFamily = Serif,
                Classes = { "studio-preview-heading" },
                FontWeight = FontWeight.Bold
            } );
            foreach ( var paragraph in Preview.Paragraphs.Take( 3 ) )
            {
                text.Children.Add( PreviewParagraph( paragraph ) );
            }
        }
        return new ScrollViewer
        {
            Content = new Border
            {
                Classes = { "studio-paper", "studio-preview-paper" },
                Child = text
            }
        };
    }

    private static SelectableTextBlock PreviewParagraph( string paragraph ) => new()
    {
        Text = paragraph,
        TextWrapping = TextWrapping.Wrap,
        Classes = { "studio-preview-paragraph" },
        FontFamily = Serif
    };

    private Control CodePreview( bool original = false ) => new TextBox
    {
        Text = original ? Preview.Source.Replace( Preview.RevisedWord, Preview.OriginalWord ) : Preview.Source,
        IsReadOnly = true,
        AcceptsReturn = true,
        AcceptsTab = true,
        FontFamily = Mono,
        Classes = { "studio-preview-code" },
        TextWrapping = TextWrapping.NoWrap
    };

    private Control PdfPreview() => new Grid
    {
        RowDefinitions = StudioLayout.Rows( "Preview.Pdf.Rows" ),
        Children =
        {
            Row( Cmd( "pdf-previous", UiText.PreviousPDFPage, "previous" ),
                Text( "7 / 286" ),
                Cmd( "pdf-next", UiText.NextPDFPage, "next" ),
                Choice( UiText.PDFZoom, UiText.FitWidth, "100%", "150%" ) ),
            At( new Border
            {
                Classes = { "studio-scan", "studio-preview-scan" },
                Child = Paper( false, false )
            }, 1 )
        }
    };

    internal T Named<T>( string name, T control ) where T : Control => RegisterControl( _names, name, control );

    private Button EditorModeButton( string id, string label )
    {
        var button = Cmd( id, label );
        button.Classes.Add( "studio-editor-mode" );
        return button;
    }

    internal Button Cmd( string id, string label, string? icon = null, bool primary = false, bool checkable = false )
    {
        Button button = checkable ? new Avalonia.Controls.Primitives.ToggleButton() : new Button();
        button.Tag = id;
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Classes.Add( "studio-command-surface" );
        button.Classes.Add( primary ? "studio-primary" : "studio-command" );
        var tone = StudioCommandCatalog.ToneOf( id ) switch
        {
            CommandTone.Accent => "studio-accent-command",
            CommandTone.Success => "studio-success-command",
            CommandTone.Danger => "studio-danger-command",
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
        if ( _actionsAttached )
        {
            button.Click += async ( _, _ ) => await ExecuteAsync( id );
            Views.Register( () => Commands[ id ].Remove( button ) );
        }
        return button;
    }

    /// <summary>A command's tooltip: its name and, where it has one, the shortcut that runs it.</summary>
    private static string CommandTip( string id, string label ) =>
        StudioCommandCatalog.Definitions.FirstOrDefault( definition => definition.Id == id )?.Shortcut?.ToString() is { Length: > 0 } shortcut
            ? UiText.Format( UiText.CommandTipWithShortcut, label, shortcut )
            : label;

    private Menu Menu( string title, params ( string Label, string Id )[] entries )
    {
        var parent = new MenuItem
        {
            Header = title + " ▾"
        };
        foreach ( var ( label, id ) in entries )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id
            };
            parent.Items.Add( item );
            Track( id, item );
        }
        return new Menu
        {
            Items = { parent },
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private void Track( string id, Control control )
    {
        if ( !Commands.TryGetValue( id, out var list ) )
        {
            Commands[ id ] = list = [];
        }

        list.Add( control );
    }
}
