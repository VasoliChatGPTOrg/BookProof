using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Styling;
using System.Text.Json;
using static BookProof.Core.WorkspaceDockingState;

namespace BookProof.App;

/// <summary>The new native workspace. The mockup entry point has no book actions.</summary>
public sealed partial class StudioWindow : Window
{
    private ComboBox _inspectorStyleControl = null!;
    private TextBlock _paragraphSelectionControl = null!;
    private TextBlock _paragraphStructureControl = null!;
    private StackPanel _paragraphStructurePanel = null!;
    private WrapPanel _breadcrumbControl = null!;
    private TreeView _domTreeControl = null!;
    private TextBox _paragraphCssControl = null!;
    private StackPanel _cssCascadeControl = null!;
    private readonly Dictionary<string, TextBlock> _paragraphFormattingControls = [];
    private TextBlock _paragraphTagControl = null!;
    private TabControl _navigatorControl = null!;
    private TabControl _toolTabsControl = null!;
    private TabControl _inspectorTabsControl = null!;
    private TreeView _bookTreeControl = null!;
    private TextBox _afterChangeControl = null!;
    private StackPanel _resourceInspectionControl = null!;
    private SelectableTextBlock _resourceDetailsControl = null!;
    private Image _resourcePreviewControl = null!;
    private TextBlock _resourcePreviewStatusControl = null!;
    private TextBlock _selectedChangeDetailsControl = null!;
    private TabItem _correctionTabControl = null!;
    private TextBox _beforeChangeControl = null!;
    private TextBlock _correctionCaptionControl = null!;

    internal readonly Dictionary<string, List<Control>> Commands = new( StringComparer.Ordinal );
    private readonly NameScope _names = new();
    internal Grid Shell = null!, Body = null!;
    internal ContentControl LeftHost = null!, DocumentHost = null!, InspectorHost = null!, BottomHost = null!, EditorHost = null!;
    internal TabControl DocumentTabs = null!;
    internal TabControl Ribbon = null!;
    internal TextBlock ProjectLabel = null!, SaveLabel = null!, GlobalStatus = null!, DocumentStatus = null!;
    private Grid _statusMessages = null!, _statusDocument = null!;

    /// <summary>The live region for save, validation and change-selection results; status lines never announce.</summary>
    internal StatusAnnouncer Announcer { get; } = new();

    internal TextBlock SourcePositionStatus = null!;
    internal TextBlock PositionStatus = null!;
    internal Button ValidationStatus = null!;
    private TextBlock _globalValidationText = null!;
    internal TextBlock ZoomLabel = null!;
    internal Slider ZoomSlider = null!;
    internal WorkspaceState State;
    internal bool Mockup;
    private bool _actionsAttached;
    private readonly StudioRuntime _runtime;
    private readonly WorkspaceFiles _files;

    internal StudioOptions Options => _runtime.Options;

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
        Mockup = mockup;
        NameScope.SetNameScope( this, _names );
        Title = mockup ? UiText.PreviewWindowTitle : UiText.ApplicationName;
        Width = Options.Window.Width;
        Height = Options.Window.Height;
        MinWidth = Options.Window.MinimumWidth;
        MinHeight = Options.Window.MinimumHeight;
        Classes.Add( "studio" );
        Shell = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Shell.Rows" )
        };
        Shell.Children.Add( BuildRibbon() );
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
        DocumentHost = Named( "StudioDocument", new ContentControl
        {
            Content = BuildDocument( screen ?? "edit" )
        } );
        InspectorHost = Named( "StudioInspector", new ContentControl
        {
            Content = BuildInspector(),
            Classes = { "studio-side-panel" }
        } );
        Place( Body, LeftHost, 0, 0 );
        Place( Body, Splitter(), 0, 1 );
        Place( Body, DocumentHost, 0, 2 );
        Place( Body, Splitter(), 0, 3 );
        Place( Body, InspectorHost, 0, 4 );
        Place( Shell, Body, 1 );
        Place( Shell, BuildGlobalStatus(), 2 );
        Content = Shell;
        SizeChanged += ( _, _ ) => ApplyResponsiveWorkspace();
        ApplyResponsiveWorkspace();
        if ( !Mockup )
        {
            AttachActions();
            StartRecovery();
        }
        Closed += ( _, _ ) =>
        {
            _draftReviewRefresh.Dispose();
            Announcer.Dispose();
            if ( !_handedOver )
            {
                _runtime.Dispose();
            }
        };
    }

    /// <summary>
    /// The global status: messages and validation, the active document's side, resource, editability and source position with
    /// its Code, Split and Design views and synchronization, then work progress, reading position and zoom. Wide windows show
    /// one row; narrower ones give the document context a second row of the status bar, so no cell is squeezed out.
    /// </summary>
    private Grid BuildGlobalStatus()
    {
        var status = new Grid
        {
            ColumnDefinitions = new( "*,2*,Auto" ),
            RowDefinitions = new( "Auto,Auto" ),
            Classes = { "studio-status" }
        };
        GlobalStatus = Named( "StudioStatus", ChromeText( Mockup ? UiText.StaticPreviewStatus : UiText.LocalProcessing, "muted" ) );
        _globalValidationText = Named( "StudioValidationStatusText", Text( UiText.ValidationPending, "muted" ) );
        _globalValidationText.TextTrimming = TextTrimming.CharacterEllipsis;
        ValidationStatus = Named( "StudioValidationStatus", new Button
        {
            Content = _globalValidationText,
            Classes = { "studio-status-action" }
        } );
        Track( "validation", ValidationStatus );
        var messages = _statusMessages = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { "studio-status-messages" }
        };
        messages.Children.Add( ValidationStatus );
        Place( messages, GlobalStatus, 0, 1 );
        Place( messages, Announcer.Region, 0, 1 );
        status.Children.Add( messages );
        Place( status, _statusDocument = BuildDocumentStatus(), 0, 1 );
        ZoomLabel = Named( "StudioZoomLabel", Text( "100%" ) );
        ZoomSlider = Named( "StudioZoom", new Slider
        {
            Minimum = DocumentViewState.MinimumZoom * DocumentViewState.PercentScale,
            Maximum = DocumentViewState.MaximumZoom * DocumentViewState.PercentScale,
            Value = DocumentViewState.PercentScale,
            Classes = { "studio-status-zoom" }
        } );
        AutomationProperties.SetName( ZoomSlider, UiText.ActiveSourceZoom );
        var resetZoom = new MenuItem
        {
            Header = UiText.ResetZoom
        };
        Track( "zoom-reset", resetZoom );
        ZoomSlider.ContextMenu = new ContextMenu
        {
            Items = { resetZoom }
        };
        PositionStatus = Named( "StudioPositionStatus", Text( "", "muted" ) );
        PositionStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        var localProcessing = Named( "StudioLocalProcessing", Text( UiText.LocalProcessing, "muted" ) );
        AutomationProperties.SetName( localProcessing, UiText.BookContentIsProcessedLocally );
        ToolTip.SetTip( localProcessing, UiText.ReadingEditingComparisonValidationAndPDFRenderingProcessBook );
        Place( status,
            Row( WorkStatus(), localProcessing, Text( "│", "muted" ), PositionStatus, Text( "│", "muted" ), ZoomLabel, ZoomSlider ),
            0,
            2 );
        return status;
    }

    /// <summary>Gives the document context its own status row below the width at which one row holds every status cell.</summary>
    private void ArrangeGlobalStatus( double width )
    {
        var oneRow = width >= StudioLayout.Number( "Status.SingleRowWidth" );
        Grid.SetRow( _statusDocument, oneRow ? 0 : 1 );
        Grid.SetColumn( _statusDocument, oneRow ? 1 : 0 );
        Grid.SetColumnSpan( _statusDocument, oneRow ? 1 : 3 );
        Grid.SetColumnSpan( _statusMessages, oneRow ? 1 : 2 );
    }

    /// <summary>
    /// The active pane's document identity, which shortens before the source position beside it, followed by the Code, Split
    /// and Design views and synchronization of that pane.
    /// </summary>
    private Grid BuildDocumentStatus()
    {
        var document = new Grid
        {
            ColumnDefinitions = new( "*,Auto,Auto" ),
            Classes = { "studio-status-document" }
        };
        DocumentStatus = Named( "StudioDocumentStatus", Text( Mockup ? UiText.Format( UiText.TwoPartDetail, BookSide.Revision, "Predgovor.xhtml" ) : "", "muted" ) );
        DocumentStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        document.Children.Add( DocumentStatus );
        SourcePositionStatus = Named( "StudioSourcePosition", Text( "", "muted" ) );
        SourcePositionStatus.IsVisible = false;
        SourcePositionStatus.Classes.Add( "studio-source-position" );
        Place( document, SourcePositionStatus, 0, 1 );
        Place( document, Row( EditorModeButton( "view-code", UiText.Code ), EditorModeButton( "view-split", UiText.Split ), EditorModeButton( "view-design", UiText.Design ), SyncControl() ), 0, 2 );
        return document;
    }

    /// <summary>The application mark and name lead the ribbon's tab row; the name gives way to the tabs in narrow windows.</summary>
    private StackPanel RibbonIdentity()
    {
        _applicationName = Text( UiText.ApplicationName, "brand" );
        var identity = Row( Named( "StudioBrandMark", BrandMark.Create() ), _applicationName );
        identity.Classes.Add( "studio-ribbon-identity" );
        return identity;
    }

    /// <summary>After the ribbon tabs, the book title shortens as the row narrows and keeps its save state beside it.</summary>
    private Grid RibbonDocumentTitle()
    {
        var title = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { "studio-title-bar" }
        };
        ProjectLabel = Named( "StudioProjectTitle", ChromeText( Mockup ? Preview.Title : UiText.StartOpenBook ) );
        SaveLabel = Named( "StudioSaveState", Text( Mockup ? UiText.Preview : UiText.Saved, "muted" ) );
        title.Children.Add( ProjectLabel );
        Place( title, SaveLabel, 0, 1 );
        return title;
    }

    private Control BuildNavigation()
    {
        var tabs = _navigatorControl = Named( "StudioNavigator", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        _changesPanel = new( _names, icon => Glyph( icon ), Mockup ? Preview.Excerpts : null );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Changes,
            Tag = ChangesPane,
            Content = _changesPanel
        } );
        var tree = _bookTreeControl = Named( "StudioBookTree", new TreeView
        {
            Classes = { "studio-book-tree" },
            ClipToBounds = true
        } );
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
            Header = UiText.Book,
            Tag = BookPane,
            Content = tree
        } );
        SelectTab( tabs, WorkspaceTabs.PaneId( WorkspaceTabs.DefaultNavigator( State.Mode ) ) );
        return Surface( tabs );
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
        var editor = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Document.Rows" )
        };
        var documents = DocumentTabs = Named( "StudioDocumentTabs", new TabControl
        {
            SelectedIndex = 0,
            Classes = { "studio-documents" }
        } );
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
        editor.Children.Add( documents );
        Place( editor, EditorHost = Named( "StudioEditorContent", new ContentControl
        {
            Content = Mockup ? PreviewDocument( screen ) : null
        } ), 1 );
        Place( editor, Splitter( true ), DocumentToolDividerRow );
        BottomHost = Named( "StudioBottom", new ContentControl
        {
            Content = BuildBottom()
        } );
        Place( editor, BottomHost, DocumentToolRow );
        return editor;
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

    private Control BuildInspector()
    {
        var stack = new StackPanel
        {
            Classes = { "studio-inspector-content" }
        };
        stack.Children.Add( InspectorHeader() );
        stack.Children.Add( _selectedChangeDetailsControl = Named( "StudioSelectedChangeDetails", new TextBlock
        {
            Text = UiText.NoSelectedChange,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } ) );
        var tabs = _inspectorTabsControl = Named( "StudioInspectorTabs", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        tabs.Items.Add( InspectorTabItem( UiText.Text, InspectorTab.Text, InspectorTextFields() ) );
        tabs.Items.Add( InspectorTabItem( UiText.Structure, InspectorTab.Structure, InspectorStructure() ) );
        tabs.Items.Add( InspectorTabItem( UiText.Css, InspectorTab.Css, InspectorCss() ) );
        stack.Children.Add( tabs );
        stack.Children.Add( BuildValidationInspector() );
        stack.Children.Add( BuildPdfInspector() );
        return Surface( new ScrollViewer
        {
            Content = stack
        } );
    }

    private Grid InspectorHeader()
    {
        var header = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        header.Children.Add( Heading( UiText.Inspector ) );
        Place( header, IconCommand( "hide-inspector", UiText.HideInspector, "close" ), 0, 1 );
        return header;
    }

    private static TabItem InspectorTabItem( string header, InspectorTab tab, Control content ) => new()
    {
        Header = header,
        Tag = tab,
        Content = content
    };

    /// <summary>The selected paragraph's style, computed typography and formatting commands.</summary>
    private StackPanel InspectorTextFields()
    {
        var fields = new StackPanel
        {
            Classes = { "studio-inspector-text" }
        };
        fields.Children.Add( _paragraphSelectionControl = Named( "StudioParagraphSelection", new TextBlock
        {
            Text = UiText.SelectAParagraphToInspectOrStyleIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } ) );
        fields.Children.Add( InspectorField( UiText.Style, _inspectorStyleControl = Named( "StudioInspectorStyle", new ComboBox
        {
            ItemsSource = BookStyles.Defaults,
            PlaceholderText = UiText.SelectAParagraph,
            IsEnabled = false
        } ) ) );
        foreach ( var ( property, label, name ) in ParagraphFormattingFields )
        {
            var value = Named( name, Text( NoInspectorValue ) );
            value.TextWrapping = TextWrapping.Wrap;
            ToolTip.SetTip( value, UiText.ParagraphFormattingValuesHelp );
            _paragraphFormattingControls[ property ] = value;
            fields.Children.Add( InspectorField( label, value ) );
        }
        fields.Children.Add( InspectorField( UiText.Tag, _paragraphTagControl = Named( "StudioParagraphTag", Text( NoInspectorValue ) ) ) );
        fields.Children.Add( InspectorField( UiText.ChangeParagraphTag, ParagraphTagChoice() ) );
        fields.Children.Add( InspectorField( UiText.Language, ParagraphLanguageField() ) );
        fields.Children.Add( InspectorField( UiText.SelectedTextFont, Row( FontFamilyChoice( "StudioInspectorFontFamily" ), FontSizeChoice( "StudioInspectorFontSize" ) ) ) );
        fields.Children.Add( Cmd( ModifyStyleCommand, UiText.ModifyStyle, "stylesheet" ) );
        fields.Children.Add( Cmd( DirectParagraphCommand, UiText.DirectParagraphFormatting, "settings" ) );
        fields.Children.Add( Row( InlineFormattingControls(), CharacterColorControls() ) );
        fields.Children.Add( ListEditingControls() );
        fields.Children.Add( TableEditingControls() );
        fields.Children.Add( Row( IconCommand( "align-left", UiText.AlignLeft, "align-left" ), IconCommand( "align-center", UiText.AlignCenter, "align-center" ), IconCommand( "justify", UiText.Justify, "justify" ), ParagraphLayoutControls() ) );
        return fields;
    }

    /// <summary>The selected paragraph's element path, or a binary resource's metadata, preview and replacement from the explorer.</summary>
    private Grid InspectorStructure() => new()
    {
        Classes = { "studio-inspector-detail" },
        Children =
        {
            ( _paragraphStructurePanel = Named( "StudioParagraphStructurePanel",
                new StackPanel
            {
                Classes = { "studio-dom-structure" },
                Children =
                {
                    ( _paragraphStructureControl = Named( "StudioParagraphStructure", WrappedText( UiText.SelectAParagraphToInspectItsStructure ) ) ),
                    ( _breadcrumbControl = Named( "StudioBreadcrumb", new WrapPanel
                    {
                        Classes = { "studio-breadcrumb" }
                    } ) ),
                    ( _domTreeControl = Named( "StudioDomTree", new TreeView
                    {
                        Classes = { "studio-dom-tree" }
                    } ) )
                }
            } ) ),
            ( _resourceInspectionControl = Named( "StudioResourceInspection", ResourceInspection() ) )
        }
    };

    /// <summary>A binary resource's committed metadata, its preview and the command that replaces it.</summary>
    private StackPanel ResourceInspection() => new()
    {
        IsVisible = false,
        Classes = { "studio-resource-inspection" },
        Children =
        {
            ( _resourceDetailsControl = Named( "StudioResourceDetails", new SelectableTextBlock
            {
                TextWrapping = TextWrapping.Wrap
            } ) ),
            ( _resourcePreviewControl = Named( "StudioResourcePreview", new Image
            {
                IsVisible = false,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Classes = { "studio-resource-preview" }
            } ) ),
            ( _resourcePreviewStatusControl = Named( "StudioResourcePreviewStatus", WrappedText( "" ) ) ),
            Cmd( "replace-resource", UiText.ReplaceResourceCommand, "replace" )
        }
    };

    /// <summary>The computed CSS preview of the selected paragraph and a link to its stylesheet.</summary>
    private StackPanel InspectorCss() => new()
    {
        Classes = { "studio-inspector-detail", "studio-inspector-css" },
        Children =
        {
            Text( UiText.ComputedPreview, "muted" ),
            ( _paragraphCssControl = Named( "StudioParagraphCss", new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                FontFamily = Mono,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-inspector-css-preview" }
            } ) ),
            Text( UiText.CssCascade, "muted" ),
            ( _cssCascadeControl = Named( "StudioCssCascade", new StackPanel
            {
                Classes = { "studio-css-cascade" }
            } ) ),
            Cmd( "stylesheet", UiText.OpenStylesheet, "stylesheet" )
        }
    };

    private TabControl BuildBottom()
    {
        var tabs = _toolTabsControl = Named( "StudioToolTabs", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        tabs.Items.Add( _correctionTabControl = Named( "StudioCorrectionTab", new TabItem
        {
            Header = UiText.Correction,
            Tag = CorrectionPane,
            Content = BuildCorrection(),
            IsVisible = State.Mode == WorkMode.Compare
        } ) );
        var problems = BuildProblems();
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
                        Children = { BuildValidationScope(), BuildSourceDiagnostics(), problems }
                    }
                } )
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.FindInEPUB,
            Tag = FindPane,
            Content = BuildFindPanel()
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.PDFAlignment,
            Tag = PdfAlignmentPane,
            Content = BuildPdfAlignmentPanel()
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

    internal T Named<T>( string name, T control ) where T : Control
    {
        control.Name = name;
        _names.Register( name, control );
        return control;
    }

    private Button EditorModeButton( string id, string label )
    {
        var button = Cmd( id, label );
        button.Classes.Add( "studio-editor-mode" );
        return button;
    }

    internal Button Cmd( string id, string label, string? icon = null, bool primary = false )
    {
        var button = new Button
        {
            Tag = id,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "studio-command-surface", primary ? "studio-primary" : "studio-command" }
        };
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
        Track( id, button );
        if ( _actionsAttached )
        {
            button.Click += async ( _, _ ) => await ExecuteAsync( id );
            Views.Register( () => Commands[ id ].Remove( button ) );
        }
        return button;
    }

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
