using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Styling;
using System.Text.Json;

namespace BookProof.App;

/// <summary>The new native workspace. The mockup entry point has no book actions.</summary>
public sealed partial class StudioWindow : Window
{
    internal readonly Dictionary<string, List<Control>> Commands = new( StringComparer.Ordinal );
    private readonly NameScope _names = new();
    private static readonly IReadOnlyDictionary<string, StreamGeometry> IconGeometries = ReadIcons();
    internal Grid Shell = null!, Body = null!;
    internal ContentControl LeftHost = null!, DocumentHost = null!, InspectorHost = null!, BottomHost = null!, EditorHost = null!;
    internal TabControl DocumentTabs = null!;
    internal TabControl Ribbon = null!;
    internal TextBlock ProjectLabel = null!, SaveLabel = null!, GlobalStatus = null!, DocumentStatus = null!, AppearanceStatus = null!;
    internal TextBlock SourcePositionStatus = null!;
    internal TextBlock PositionStatus = null!;
    internal Button ValidationStatus = null!;
    private TextBlock _globalValidationText = null!;
    internal TextBlock ZoomLabel = null!;
    internal Slider ZoomSlider = null!;
    internal string Screen;
    internal WorkspaceState State;
    internal bool Mockup;
    private bool _actionsAttached;
    private readonly StudioRuntime _runtime;

    internal StudioOptions Options => _runtime.Options;

    private sealed record PreviewBook( string Title, string Heading, string Subtitle, string NextHeading, string OriginalWord, string RevisedWord, string OriginalSnippet, string RevisionSnippet, string[] Excerpts, string[] Paragraphs, string Source );

    private static readonly PreviewBook Preview = ReadPreviewBook();
    internal static readonly string[] Paragraphs = Preview.Paragraphs;
    internal static readonly string SampleSource = Preview.Source;

    private static PreviewBook ReadPreviewBook()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Preview/book.json" ) );
        return JsonSerializer.Deserialize<PreviewBook>( stream ) ?? throw new InvalidDataException( UiText.PreviewBookDataIsMissing );
    }

    public StudioWindow( string screen = "compare", bool mockup = true, ReviewAnalysis? analysis = null )
        : this( StudioRuntime.Create( analysis ), screen, mockup )
    {
    }

    internal StudioWindow( StudioRuntime runtime, string screen = "compare", bool mockup = true )
    {
        _runtime = runtime;
        _analysis = runtime.Analysis;
        _search = runtime.Search;
        PdfRenderer = runtime.Pdf;
        _commandRouter = new( GetCommandUnavailable );
        Screen = screen;
        State = WorkspaceState.ForPreview( screen );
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
            RowDefinitions = new( "40,Auto,*,26" )
        };
        Shell.Children.Add( BuildTitle() );
        Place( Shell, BuildRibbon(), 1 );
        Body = new Grid
        {
            ColumnDefinitions = new( "260,5,*,5,250" ),
            Margin = new Thickness( 6, 4 )
        };
        LeftHost = Named( "StudioLeft", new ContentControl
        {
            Content = BuildNavigation(),
            Margin = new Thickness( 0, 34, 0, 0 )
        } );
        DocumentHost = Named( "StudioDocument", new ContentControl
        {
            Content = BuildDocument( screen )
        } );
        InspectorHost = Named( "StudioInspector", new ContentControl
        {
            Content = BuildInspector(),
            Margin = new Thickness( 0, 34, 0, 0 )
        } );
        Place( Body, LeftHost, 0, 0 );
        Place( Body, Splitter(), 0, 1 );
        Place( Body, DocumentHost, 0, 2 );
        Place( Body, Splitter(), 0, 3 );
        Place( Body, InspectorHost, 0, 4 );
        Place( Shell, Body, 2 );
        var status = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { "studio-status" },
            Margin = new Thickness( 8, 0 )
        };
        GlobalStatus = Named( "StudioStatus", ChromeText( "Design preview · no book actions · local processing", "muted" ) );
        _globalValidationText = Named( "StudioValidationStatusText", Text( UiText.ValidationPending, "muted" ) );
        _globalValidationText.TextTrimming = TextTrimming.CharacterEllipsis;
        ValidationStatus = Named( "StudioValidationStatus", new Button
        {
            Content = _globalValidationText,
            MaxWidth = 220,
            Height = 24,
            MinHeight = 24,
            Padding = new Thickness( 4, 0 ),
            Classes = { "studio-status-action" }
        } );
        Track( "validation", ValidationStatus );
        var messages = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            ColumnSpacing = 12
        };
        messages.Children.Add( ValidationStatus );
        Place( messages, GlobalStatus, 0, 1 );
        status.Children.Add( messages );
        ZoomLabel = Named( "StudioZoomLabel", Text( "100%" ) );
        ZoomSlider = Named( "StudioZoom", new Slider
        {
            Minimum = 10,
            Maximum = 500,
            Value = 100,
            Width = 90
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
            Row( localProcessing, Text( "│", "muted" ), PositionStatus, AppearanceStatus = Named( "StudioAppearanceStatus", Text( UiText.Light ) ), Text( "│", "muted" ), ZoomLabel, ZoomSlider ),
            0,
            1 );
        Place( Shell, status, 3 );
        Content = Shell;
        ActualThemeVariantChanged += ( _, _ ) => UpdateAppearanceStatus();
        UpdateAppearanceStatus();
        SizeChanged += ( _, _ ) => ApplyResponsiveWorkspace();
        ApplyResponsiveWorkspace();
        if ( !Mockup )
        {
            AttachActions();
        }
        Closed += ( _, _ ) => _runtime.Dispose();
    }

    private void UpdateAppearanceStatus()
    {
        AppearanceStatus.Text = ActualThemeVariant == ThemeVariant.Dark ? "Dark" : "Light";
        ToolTip.SetTip( AppearanceStatus, UiText.AppAppearance + StudioAppearance.Current );
    }

    private Control BuildTitle()
    {
        var header = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto,Auto" ),
            ColumnSpacing = 8,
            Margin = new Thickness( 12, 4 )
        };
        var logo = Named( "StudioBrandMark", BrandMark.Create() );
        ProjectLabel = Named( "StudioProjectTitle", ChromeText( Preview.Title ) );
        SaveLabel = Named( "StudioSaveState", Text( UiText.Preview, "muted" ) );
        header.Children.Add( Row( logo, Text( UiText.ApplicationName, "brand" ), Text( "│", "muted" ) ) );
        Place( header, ProjectLabel, 0, 1 );
        Place( header, SaveLabel, 0, 2 );
        var search = OutlineCommand( "command-search", UiText.SearchCommands, "search" );
        search.Width = 250;
        search.HorizontalContentAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip( search, UiText.SearchCommandsCtrlQOrCtrlCmdShiftP );
        Place( header, Row( search, IconCommand( "settings", UiText.Settings, "settings" ) ), 0, 3 );
        return header;
    }

    private Control BuildNavigation()
    {
        var tabs = Named( "StudioNavigator", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        var changes = new Grid
        {
            RowDefinitions = new( "Auto,Auto,Auto,*,Auto" )
        };
        changes.Children.Add( Named( "StudioChangeCount", Heading( UiText.Label24Changes ) ) );
        Place( changes, Named( "StudioChangeSearch", Field( UiText.SearchChanges ) ), 1 );
        Place( changes, Row( Named( "StudioReviewFilter", Choice( UiText.ReviewFilter, "All", "Pending", "Reviewed" ) ), Named( "StudioReviewedCount", Text( UiText.Label8Reviewed, "muted" ) ) ), 2 );
        var list = Named( "StudioChanges", new ListBox
        {
            SelectedIndex = 0,
            Classes = { "studio-changes" }
        } );
        var entries = new[]
        {
            ( "OCR correction", Preview.Excerpts[ 0 ], "error" ),
            ( "Punctuation", Preview.Excerpts[ 1 ], "warning" ),
            ( "Missing word", Preview.Excerpts[ 2 ], "plus" ),
            ( "Paragraph break", Preview.Excerpts[ 3 ], "paragraph" ),
            ( "Italic style", Preview.Excerpts[ 4 ], "italic" )
        };
        foreach ( var ( title, excerpt, icon ) in entries )
        {
            list.Items.Add( Row( Glyph( icon ),
                new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        Text( title, "strong" ),
        Text( "Predgovor.xhtml · ¶3 · p. 7", "muted" ),
        new TextBlock
                    {
                        Text = excerpt,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 165
                    }
                    }
                } ) );
        }

        Place( changes, list, 3 );
        Place( changes,
            new StackPanel
            {
                Margin = new Thickness( 8 ),
                Spacing = 5,
                Children =
                {
                    Named( "StudioReviewProgressLabel", Text( UiText.Label8Of24Reviewed, "muted" ) ),
        Named( "StudioReviewProgress", new ProgressBar
                {
                    Value = 33,
            Height = 4
                } )
                }
            },
            4 );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Changes,
            Content = changes
        } );
        var tree = Named( "StudioBookTree", new TreeView
        {
            Margin = new Thickness( 5 ),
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
            Items = { refresh }
        };
        tree.Items.Add( new TreeViewItem
        {
            Header = Preview.Title + ".epub",
            IsExpanded = true,
            Items =
            {
                new TreeViewItem
                {
                    Header = UiText.Text,
                    IsExpanded = true,
                    Items =
                    {
                        new TreeViewItem
                        {
                            Header = "Predgovor.xhtml"
                        },
                        new TreeViewItem
                        {
                            Header = "Uvod.xhtml"
                        }
                    }
                },
                new TreeViewItem
                {
                    Header = UiText.Styles,
                    Items =
                    {
                        new TreeViewItem
                        {
                            Header = UiText.BookCss
                        }
                    }
                },
                new TreeViewItem
                {
                    Header = UiText.Images
                },
                new TreeViewItem
                {
                    Header = UiText.Fonts
                },
                new TreeViewItem
                {
                    Header = UiText.PackageOpf
                }
            }
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Book,
            Content = tree
        } );
        tabs.SelectedIndex = State.Mode == WorkMode.Edit ? 1 : 0;
        return Surface( tabs );
    }

    internal Control BuildDocument( string screen )
    {
        var editor = new Grid
        {
            RowDefinitions = new( "34,*,30,5,150" )
        };
        var documents = DocumentTabs = Named( "StudioDocumentTabs", new TabControl
        {
            SelectedIndex = 0,
            Classes = { "studio-documents" }
        } );
        documents.Items.Add( new TabItem
        {
            Header = Row( Glyph( "document" ), Text( "Predgovor.xhtml" ), IconCommand( "close-tab", UiText.CloseDocument, "close" ) )
        } );
        documents.Items.Add( new TabItem
        {
            Header = "Uvod.xhtml"
        } );
        editor.Children.Add( documents );
        Control content = screen switch
        {
            "edit" => SourcePane( "REVISION", "Kant_revision.epub", Paper( false, true ) ),
            "split" => Columns( SourcePane( "HTML SOURCE", "Predgovor.xhtml", CodePreview() ), SourcePane( "DESIGN", "Linked preview · editable", Paper( false, false ) ) ),
            "code" => Columns( SourcePane( "ORIGINAL", "Kant_original.epub", CodePreview( true ) ), SourcePane( "REVISION", "Kant_revision.epub", CodePreview() ) ),
            "pdf" => Columns( SourcePane( "ORIGINAL PDF", "Kant_scan.pdf", PdfPreview() ), SourcePane( "ORIGINAL EPUB", "Kant_original.epub", Paper( true, false ) ), SourcePane( "REVISED EPUB", "Kant_revision.epub", Paper( false, false ) ) ),
            _ => Columns( SourcePane( "ORIGINAL", "Kant_original.epub", Paper( true, false ) ), SourcePane( "REVISION", "Kant_revision.epub", Paper( false, false ) ) )
        };
        Place( editor, EditorHost = Named( "StudioEditorContent", new ContentControl
        {
            Content = content
        } ), 1 );
        var local = new Grid
        {
            ColumnDefinitions = new( "*,Auto,Auto" ),
            Margin = new Thickness( 8, 0 )
        };
        DocumentStatus = Named( "StudioDocumentStatus", Text( "Revision · Predgovor.xhtml", "muted" ) );
        DocumentStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        local.Children.Add( DocumentStatus );
        SourcePositionStatus = Named( "StudioSourcePosition", Text( "", "muted" ) );
        SourcePositionStatus.IsVisible = false;
        SourcePositionStatus.Margin = new Thickness( 8, 0 );
        Place( local, SourcePositionStatus, 0, 1 );
        Place( local, Row( EditorModeButton( "view-code", UiText.Code ), EditorModeButton( "view-split", UiText.Split ), EditorModeButton( "view-design", UiText.Design ), SyncControl() ), 0, 2 );
        Place( editor, local, 2 );
        Place( editor, Splitter( true ), 3 );
        BottomHost = Named( "StudioBottom", new ContentControl
        {
            Content = BuildBottom()
        } );
        Place( editor, BottomHost, 4 );
        return editor;
    }

    private Control BuildInspector()
    {
        var stack = new StackPanel
        {
            Margin = new Thickness( 10 ),
            Spacing = 12
        };
        var header = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        header.Children.Add( Heading( UiText.Inspector ) );
        Place( header, IconCommand( "hide-inspector", UiText.HideInspector, "close" ), 0, 1 );
        stack.Children.Add( header );
        stack.Children.Add( Named( "StudioSelectedChangeDetails", new TextBlock
        {
            Text = UiText.NoSelectedChange,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } ) );
        var tabs = Named( "StudioInspectorTabs", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        var fields = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness( 0, 8 )
        };
        fields.Children.Add( Named( "StudioParagraphSelection", new TextBlock
        {
            Text = UiText.SelectAParagraphToInspectOrStyleIt,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } ) );
        fields.Children.Add( InspectorField( UiText.Style, Named( "StudioInspectorStyle", new ComboBox
        {
            ItemsSource = BookStyles.Defaults,
            PlaceholderText = UiText.SelectAParagraph,
            IsEnabled = false
        } ) ) );
        fields.Children.Add( InspectorField( UiText.Font, Named( "StudioParagraphFont", Text( "—" ) ) ) );
        fields.Children.Add( InspectorField( UiText.Size, Named( "StudioParagraphSize", Text( "—" ) ) ) );
        fields.Children.Add( InspectorField( UiText.Spacing, Named( "StudioParagraphSpacing", Text( "—" ) ) ) );
        fields.Children.Add( InspectorField( UiText.Tag, Named( "StudioParagraphTag", Text( "—" ) ) ) );
        fields.Children.Add( Cmd( "modify-style", UiText.ModifyStyle, "stylesheet" ) );
        fields.Children.Add( Row( IconCommand( "bold", UiText.Bold, "bold" ), IconCommand( "italic", UiText.Italic, "italic" ), IconCommand( "underline", UiText.Underline, "underline" ) ) );
        fields.Children.Add( Row( IconCommand( "align-left", UiText.AlignLeft, "align-left" ), IconCommand( "align-center", UiText.AlignCenter, "align-center" ), IconCommand( "justify", UiText.Justify, "justify" ) ) );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Text,
            Content = fields
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Structure,
            Content = new Grid
            {
                Margin = new Thickness( 0, 10 ),
                Children =
                {
                    Named( "StudioParagraphStructure", new TextBlock
                    {
                        Text = UiText.SelectAParagraphToInspectItsStructure,
                        TextWrapping = TextWrapping.Wrap
                    } ),
                    Named( "StudioResourceDetails", new SelectableTextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        IsVisible = false
                    } )
                }
            }
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Css,
            Content = new StackPanel
            {
                Spacing = 8,
                Margin = new Thickness( 0, 10 ),
                Children =
                {
                    Text( UiText.ComputedPreview, "muted" ),
                    Named( "StudioParagraphCss", new TextBox
                    {
                        IsReadOnly = true,
                        AcceptsReturn = true,
                        FontFamily = Mono,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                        MinHeight = 180
                    } ),
                    Cmd( "stylesheet", UiText.OpenStylesheet, "stylesheet" )
                }
            }
        } );
        stack.Children.Add( tabs );
        stack.Children.Add( new Expander
        {
            Header = UiText.Validation,
            IsExpanded = true,
            Content = Named( "StudioInspectorValidation", new TextBlock
            {
                Text = UiText.OpenARevisionToValidateIt,
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-muted" }
            } )
        } );
        stack.Children.Add( BuildPdfInspector() );
        return Surface( new ScrollViewer
        {
            Content = stack
        } );
    }

    private TabControl BuildBottom()
    {
        var tabs = Named( "StudioToolTabs", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        var correction = new Grid
        {
            RowDefinitions = new( "28,*" ),
            ColumnDefinitions = new( "*,*,Auto" ),
            ColumnSpacing = 8,
            Margin = new Thickness( 8, 0, 8, 8 )
        };
        var caption = Named( "StudioCorrectionCaption", Text( UiText.Change1Of24OCRCorrection, "muted" ) );
        Grid.SetColumnSpan( caption, 3 );
        correction.Children.Add( caption );
        Place( correction, Labeled( UiText.Original, Named( "StudioBeforeChange", new TextBox
        {
            Text = Preview.OriginalSnippet,
            IsReadOnly = true
        } ) ), 1 );
        Place( correction, Labeled( UiText.Revision, Named( "StudioAfterChange", new TextBox
        {
            Text = Preview.RevisionSnippet
        } ) ), 1, 1 );
        Place( correction,
            Row( Cmd( "restore", UiText.Restore, "restore" ), Cmd( "apply-next", UiText.ApplyNext, "apply-next", true ), Cmd( "reviewed", UiText.MarkReviewed, "reviewed" ) ),
            1,
            2 );
        tabs.Items.Add( Named( "StudioCorrectionTab", new TabItem
        {
            Header = UiText.Correction,
            Content = correction,
            IsVisible = State.Mode == WorkMode.Compare
        } ) );
        var problems = BuildProblems();
        tabs.Items.Add( new TabItem
        {
            Header = UiText.Validation,
            Content = Named( "StudioValidationScroll",
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new StackPanel
                    {
                        Children =
                        {
                            Named( "StudioValidationScope", new TextBlock
                        {
                            Text = UiText.NoRevisionValidated,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness( 8 ),
                Classes = { "studio-muted" }
                        } ),
            BuildSourceDiagnostics(),
            problems
                        }
                    }
                } )
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.FindInEPUB,
            Content = BuildFindPanel()
        } );
        tabs.Items.Add( new TabItem
        {
            Header = UiText.PDFAlignment,
            Content = BuildPdfAlignmentPanel()
        } );
        tabs.SelectedIndex = State.Mode == WorkMode.Edit ? 1 : 0;
        return tabs;
    }

    internal Control Paper( bool original, bool entire )
    {
        var text = new StackPanel
        {
            Margin = new Thickness( 28, 20 ),
            Spacing = 14
        };
        text.Children.Add( new TextBlock
        {
            Text = Preview.Heading,
            FontSize = 25,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif
        } );
        text.Children.Add( new TextBlock
        {
            Text = Preview.Subtitle,
            FontSize = 16,
            FontStyle = FontStyle.Italic,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif,
            Margin = new Thickness( 0, 0, 0, 12 )
        } );
        for ( var i = 0; i < Paragraphs.Length; i ++ )
        {
            var p = Paragraphs[ i ];
            if ( original )
            {
                p = p.Replace( Preview.RevisedWord, Preview.OriginalWord );
            }

            var block = new SelectableTextBlock
            {
                Text = p,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 16,
                LineHeight = 25,
                FontFamily = Serif
            };
            text.Children.Add( block );
        }
        if ( entire )
        {
            text.Children.Add( Text( "──── Text/Uvod.xhtml · Chapter boundary ────", "muted" ) );
            text.Children.Add( new TextBlock
            {
                Text = Preview.NextHeading,
                FontFamily = Serif,
                FontSize = 25,
                FontWeight = FontWeight.Bold
            } );
            foreach ( var p in Paragraphs.Take( 3 ) )
            {
                text.Children.Add( new SelectableTextBlock
                {
                    Text = p,
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = Serif,
                    FontSize = 16,
                    LineHeight = 25
                } );
            }
        }
        return new ScrollViewer
        {
            Content = new Border
            {
                Classes = { "studio-paper" },
                Child = text,
                Margin = new Thickness( 7 ),
                MinHeight = 560
            }
        };
    }

    private Control CodePreview( bool original = false ) => new TextBox
    {
        Text = original ? SampleSource.Replace( Preview.RevisedWord, Preview.OriginalWord ) : SampleSource,
        IsReadOnly = true,
        AcceptsReturn = true,
        AcceptsTab = true,
        FontFamily = Mono,
        FontSize = 13,
        BorderThickness = new Thickness( 0 ),
        Padding = new Thickness( 12 ),
        TextWrapping = TextWrapping.NoWrap
    };

    private Control PdfPreview() => new Grid
    {
        RowDefinitions = new( "32,*" ),
        Children =
        {
            Row( Cmd( "pdf-previous", UiText.PreviousPDFPage, "previous" ), Text( "7 / 286" ), Cmd( "pdf-next", UiText.NextPDFPage, "next" ), Choice( UiText.PDFZoom, "Fit width", "100%", "150%" ) ),
            At( new Border
            {
                Classes = { "studio-scan" },
                Margin = new Thickness( 7 ),
                Child = Paper( false, false )
            }, 1 )
        }
    };

    internal Control SourcePane( string title, string filename, Control content, BookSide? bookSide = null, string? role = null )
    {
        var grid = new Grid
        {
            RowDefinitions = new( "30,*" )
        };
        var header = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto" )
        };
        var sourceIcon = Glyph( title.Contains( "ORIGINAL" ) ? "lock" : title == "HTML SOURCE" ? "code" : "edit" );
        header.Children.Add( Row( sourceIcon, Text( title, "strong" ) ) );
        var file = ChromeText( filename, "muted" );
        file.Classes.Add( "studio-source-filename" );
        file.Margin = new Thickness( 8, 0, 0, 0 );
        Place( header, file, 0, 1 );
        var heading = new Border
        {
            Classes = { "studio-source" },
            Padding = new Thickness( 10, 5 ),
            Child = header
        };
        if ( bookSide is not null || role is not null )
        {
            var roleText = ChromeText( role ?? "", "muted" );
            roleText.Margin = new Thickness( 8, 0, 0, 0 );
            roleText.Classes.Add( "studio-source-role" );
            Place( header, roleText, 0, 2 );
            if ( bookSide is { } side )
            {
                AttachBookSourceHeader( side, heading, file, roleText, ( Viewbox ) sourceIcon );
            }
            else
            {
                var identity = $"{title} · {filename} · {role}";
                Describe( heading, identity );
                if ( title == "ORIGINAL PDF" )
                {
                    _pdfSourceHeader = heading;
                    heading.Name = "StudioPdfSourceHeader";
                    heading.Classes.Add( "studio-read-only" );
                    heading.Classes.Set( "studio-active-source", _pdfFocused );
                    Views.Register( () =>
                    {
                        if ( ReferenceEquals( _pdfSourceHeader, heading ) )
                        {
                            _pdfSourceHeader = null;
                        }
                    } );
                }
            }
        }
        if ( title.Contains( "REVISION" ) || title.Contains( "REVISED" ) )
        {
            heading.Classes.Add( "studio-revision-header" );
        }

        grid.Children.Add( heading );
        Place( grid, content, 1 );
        return Surface( grid );
    }

    internal T Named<T>( string name, T control ) where T : Control
    {
        control.Name = name;
        _names.Register( name, control );
        return control;
    }

    private Button EditorModeButton( string id, string label )
    {
        var button = Cmd( id, label );
        button.MinHeight = 20;
        button.Padding = new Thickness( 4, 0 );
        button.FontSize = 11;
        return button;
    }

    internal Button Cmd( string id, string label, string? icon = null, bool primary = false )
    {
        var button = new Button
        {
            Tag = id,
            Padding = new Thickness( 8, 5 ),
            MinHeight = 30,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { primary ? "studio-primary" : "studio-command" }
        };
        if ( id is "open-revision" or "previous" or "next" or "reviewed" )
        {
            button.Classes.Add( "studio-accent-command" );
        }

        if ( id == "accept" )
        {
            button.Classes.Add( "studio-success-command" );
        }

        if ( id is "open-pdf" or "reject" )
        {
            button.Classes.Add( "studio-danger-command" );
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

    internal Control Glyph( string id, string? role = null )
    {
        if ( role is not null && role is not ( "muted" or "selected" or "success" or "danger" or "warning" or "disabled" ) )
        {
            throw new ArgumentOutOfRangeException( nameof( role ) );
        }

        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 24,
            Height = 24,
            Data = IconGeometries.GetValueOrDefault( id, IconGeometries[ "document" ] ),
            StrokeThickness = 1.75,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Classes = { "studio-icon" }
        };
        if ( role is not null )
        {
            path.Classes.Add( "studio-icon-" + role );
        }

        return new Viewbox
        {
            Width = 17,
            Height = 17,
            Child = path
        };
    }

    private static IReadOnlyDictionary<string, StreamGeometry> ReadIcons()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Icons/icons.json" ) );
        using var json = JsonDocument.Parse( stream );
        return json.RootElement.GetProperty( "icons" ).EnumerateArray().ToDictionary( i => i.GetProperty( "id" ).GetString()!,
i => StreamGeometry.Parse( string.Join( " ", i.GetProperty( "paths" ).EnumerateArray().Select( p => p.GetString() ) ) ) );
    }
}
