using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite : IDisposable
{
    private int _passed, _failed;

    // Issue #676: CI runs the suite in parallel shards; nested checks run with the top-level check that contains them.
    private readonly GuiShard _shard = GuiShard.FromEnvironment();
    private int _topLevelTests, _testDepth;
    private readonly string _repositoryRoot, _tempRoot;
    private GuiCase? _case;

    private string TempDirectory => _case?.DirectoryPath ?? _tempRoot;

    private ReviewProject? _fixtureProject;
    private StudioWindow? _fixtureWindow;

    private ReviewProject FixtureProject => _fixtureProject ??= new()
    {
        Before = Sample( "original.html" ),
        After = Sample( "revision.epub" )
    };

    private StudioWindow FixtureWindow
    {
        get
        {
            if ( _fixtureWindow is not null )
                return _fixtureWindow;
            var studio = Track( ( StudioWindow ) App.CreateMainWindow( [], Scripted ) );
            studio.Show();
            Pump( studio.LoadBookAsync( BookSide.Original, FixtureProject.Before! ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, FixtureProject.After! ) );
            return _fixtureWindow = studio;
        }
    }

    internal GuiSuite( string root, string temp )
    {
        _repositoryRoot = root;
        _tempRoot = temp;
    }

    private T Track<T>( T window ) where T : Window => _case?.Track( window ) ?? window;

    /// <summary>Tracks the window that shows a dialog view a module owns, so the check closes it when it ends.</summary>
    private DialogViewWindow TrackView( DialogView view ) => Track( new DialogViewWindow( view ) );

    internal int Run()
    {
        foreach ( var scenario in new[] { "startup", "ui", "thread", "task" } )
        {
            // Issue #95 (QUALITY-11): startup, UI dispatcher and managed background failures are captured in a local crash
            // report.
            Test( "Crash report captures " + scenario + " failures in a child process", () => CrashReportChecks.Check( scenario, TempDirectory ) );
        }

        ConfigurationAndStatus();
        ValidationStatePresentation();
        SkinMetrics();
        ShellAndSources();
        RibbonMigration();
        PreferenceStoreChecks();
        WindowDisposalChecks();
        LayoutReport();
        ReferencesRibbon();
        ImportReferencesChecks();
        HeaderLayoutPicker();
        StatusIssueToggle();
        StatusProviderChecks();
        StatusSegments();
        StartComparisonChoosesOriginal();
        DockHeaders();
        ApplicationMenuSections();
        ViewDisplayChecks();
        BookContentsPanel();
        DividerUniformTypography();
        ReadOnlyChapter();
        ReadingSettingsPreview();
        SharedDialogShell();
        DesignHoverPreview();
        StyleEditorFields();
        DesignRoleEditor();
        DesignTextContextMenu();
        DockDropPreview();
        InspectorValueSources();
        WorkspaceSwitching();
        ReferenceSourceVisibility();
        BookmarkStatesAndProgress();
        BookmarkRenameAfterReload();
        BookmarkCommandOwnership();
        RibbonIconGrid();
        RibbonIconsAndTips();
        NotesPanel();
        PinnedDocumentTabs();
        NamedLayoutsWorkflow();
        CustomWorkspaceWorkflow();
        IncompleteWorkspaceCommand();
        WorkspaceDesignerWorkflow();
        PrintRibbons();
        ReadingRibbons();
        ReadingColumnsFlow();
        CleanReadingScreen();
        PrintRibbonFields();
        PrintPreviewChecks();
        PrintMarginChecks();
        PrintPaperChecks();
        PrintImpositionChecks();
        PrintSheetScalingChecks();
        PrintComparisonChecks();
        PrintOutputChecks();
        PrintOutputStaleChecks();
        PrintDiagnosticsChecks();
        TransformRuleEditorChecks();
        DialogGridPlacementChecks();
        TextNormalizationChecks();
        OcrHeuristicReviewChecks();
        EntityIndentReviewCheck();
        HeuristicRuleReviewChecks();
        StructureReviewChecks();
        CssRuleEditorChecks();
        HtmlRuleEditorChecks();
        PrintSettingsInspector();
        PaperAndDevicePickers();
        PrintSettingStatusAndHistory();
        PrintSettingEffects();
        PrintContentsFallbackSettings();
        PrintIndexSetting();
        PrintFootnoteSettings();
        PrintColumnSettings();
        PrintHyphenationPatternFinding();
        PrintSettingDependencies();
        PrintSettingDiagnostics();
        PrintInstalledFontSelector();
        PrintPageMapInspector();
        PrintSettingComputedPreview();
        PrintProfileChangeNotification();
        PrintCoverInspector();
        PrintMetadataFileImport();
        PrintProfileFindingsAndParagraphCss();
        TypingCompletion();
        PendingTypingCompletion();
        TypingCompletionDuringCommandWorkflow();
        StylesheetCompletion();
        PackageCompletion();
        ZoteroConnectionWorkflow();
        ZoteroLibraryWorkflow();
        ClosedZoteroSearch();
        ReplacedZoteroRevision();
        ZoteroUpdateRecordsWorkflow();
        ZoteroWebConnectionWorkflow();
        ZoteroPreferenceFallback();
        ZoteroWebRememberedKeyLifecycle();
        ZoteroWebUnavailableCredentialStore();
        ZoteroWebUnwritablePreference();
        ZoteroWebRememberOption();
        ZoteroWebRestartWithRememberedKey();
        LayoutDialogs();
        NotesAcrossResources();
        HomeQuickStyleGallery();
        BookContentsKeyboardAndCompare();
        BookContentsNavigation();
        SourcePageNavigationChecks();
        InspectorTableActions();
        ContextualCompareTab();
        PaneEditorModes();
        HomeTypography();
        WorkspaceFocus();
        GeneratedLists();
        DocumentViewOwnership();
        DesignStructure();
        DesignSvg();
        DesignInput();
        DesignVirtualization();
        ReviewAndPresentation();
        UniformComparisonViews();
        FileCommands();
        ValidationAndFind();
        Synchronization();
        PdfNavigation();
        Editing();
        ResourceEditing();
        InlineFormatting();
        ParagraphFormattingChecks();
        RelativeLengthChecks();
        ListEditing();
        LinkEditing();
        ImageEditing();
        TableEditing();
        FootnoteEditing();
        PageMarkerEditing();
        PasteEditing();
        CharacterFormatting();
        TypographyEditing();
        TextTransforms();
        EditingGuides();
        TransactionalHistory();
        PendingChangeStates();
        FindAndHistory();
        Docking();
        IdentityAndLayouts();
        LanguageAndSource();
        ThemeAndPdf();
        MixedSourceSyntax();
        ContrastChecks();
        PaletteAccents();
        KeyboardChecks();
        InterfaceLanguageChecks();
        ScaleAndContrastChecks();
        RecoveryChecks();
        DraftCommitChecks();
        ValidationProfileChecks();
        InertPreviewChecks();
        ResourceReplacementChecks();
        MetadataChecks();
        ContentsChecks();
        AttributeChecks();
        FileStructureChecks();
        DomStructureChecks();
        CssCascadeChecks();
        DropDownChoiceChecks();
        FontCatalogChecks();
        CharacterFontChecks();
        TextInspectorChecks();
        WorkStatusChecks();
        SessionReplacementChecks();
        LargeWorkChecks();
        DividerSyncChecks();
        SearchEverywhereChecks();
        FormatCommandChecks();
        ChangeLocationChecks();
        ChangeOverviewChecks();
        ChangeTypeChecks();
        ReviewActionChecks();
        ReviewBatchChecks();
        ReviewDecisionChecks();
        WholeBookComparisonChecks();
        SplitAxisChecks();
        DirectFormattingGuiChecks();
        StylePromotionGuiChecks();
        BookThemeGuiChecks();
        StyleOptimizationGuiChecks();
        CommandFailureChecks();
        SourceComparisonChecks();
        MergeDirectionChecks();
        PdfTextSyncChecks();
        PdfContinuousChecks();
        SmoothSyncChecks();
        PageBreakChecks();
        MovedFootnoteChecks();
        OcrDifferenceChecks();
        StylesPanelChecks();
        StyleInventoryChecks();
        StyleInventoryStylesheetDraftChecks();
        PublicationReadinessChecks();
        StructureOverviewChecks();
        DictionaryLookupChecks();
        DictionaryCommandAvailabilityChecks();
        DictionarySourceChecks();
        StaleDictionaryLookupChecks();
        ReferenceCommandAvailability();
        NavigationCommandAvailability();
        StyleCommandAvailability();
        EmptyProjectCommandAvailability();
        EditorRefreshContributions();
        ContentPlacementAvailability();
        CommandMatrixChecks();
        FocusCommandRoutingChecks();
        PdfPresentationRefusalChecks();
        DiscardWithPdfFocus();
        BreakChecks();
        SkippedChangeChecks();
        SourceRemovalChecks();
        DiffGranularityChecks();
        SelectedBatchChecks();
        ReviewReportChecks();
        FootnoteRemovalChecks();
        TableSpanChecks();
        PageListChecks();
        DesignRenameChecks();
        TypographyProofingChecks();
        LanguageProofingChecks();
        BookmarkPanelChecks();
        CitationLinkChecks();
        ReferenceUsageChecks();
        StaleReferenceUsageChecks();
        PendingReferenceUsageChecks();
        SourceCoordinatesChecks();
        RetiredCoordinateChecks();
        SourceCoordinateOcrChecks();
        SourceCoordinateRegionChecks();
        SourceCoordinateTextRegionChecks();
        SourceCoordinateCaretChecks();
        ReferenceLocatorChecks();
        ReferenceStatusChoiceChecks();
        ReferenceInlineMarkerChecks();
        ReferenceInlineMarkerPlaceChecks();
        ReferenceInlineMarkerRightToLeftChecks();
        ReferenceLocatorExportPicker();
        ReferenceLocatorBrowserExport();
        ReferenceLocatorExportSnapshot();
        EditionComparisonChecks();
        StaleEditionComparison();
        CitationInsertionChecks();
        CitationStyleChecks();
        BibliographyChecks();
        BibliographySettingsChecks();
        CitationRefreshChecks();
        CitationNoteChecks();
        AccessibilityAuditChecks();
        FindingsRegistryChecks();
        SourceLintChecks();
        ReadingAnnotationChecks();
        AnnotationCommandChecks();
        DocumentTabCommands();
        PinnedTabMovement();
        ShellCommandCoverage();
        PinnedTabAcceptance();
        DocumentSplitViews();
        SeveralDocumentSplits();
        SecondDesignView();
        RightToLeftDesignBlocks();
        RightToLeftReadingColumns();
        RightToLeftDesignSelection();
        RightToLeftColumnPosition();
        RightToLeftFindAnnotateCompare();
        FloatingDocumentWindow();
        PublishingRibbon();
        PublicationPanel();
        PublicationRoundTrip();
        AutomationWorkspace();
        AutomationSessionReplacement();
        AutomationFileRetirement();
        AutomationApplyRetirement();
        AutomationChangeSelection();
        AutomationStageRetirement();
        AutomationMoveStage();
        AutomationStageScope();
        AutomationLargeBook();
        RuleFileImportExport();
        RuleDryRunSelected();
        RuleKindTabsSwitch();
        MoveElementsEditor();
        ReadingInkChecks();
        KantCorpusChecks();
        Console.WriteLine( $"\n{_passed} GUI checks passed; {_failed} failed." + _shard.Summary( _topLevelTests ) );
        return _failed == 0 ? 0 : 1;
    }

    public void Dispose() => _case?.Dispose();

    private static DockWorkspace DockTools( Window owner, Grid root, params ( string Id, string Title, Control Content )[] tools )
    {
        root.ColumnDefinitions = new( "*,*" );
        root.RowDefinitions = new( "*,Auto" );
        var left = new TabControl();
        var right = new TabControl();
        var bottom = new TabControl();
        root.Children.Add( left );
        Grid.SetColumn( right, 1 );
        root.Children.Add( right );
        Grid.SetRow( bottom, 1 );
        root.Children.Add( bottom );
        var panes = tools.Select( tool => ( tool.Id, tool.Title, Tab: new TabItem
        {
            Header = tool.Title,
            Content = tool.Content
        }, Region: DockRegion.Left ) ).ToArray();
        foreach ( var pane in panes )
        {
            left.Items.Add( pane.Tab );
        }

        return new( owner, root, new Dictionary<DockRegion, TabControl>
        {
            {
                DockRegion.Left,
                left
            },
            {
                DockRegion.Right,
                right
            },
            {
                DockRegion.Bottom,
                bottom
            }
        }, panes );
    }

    private Book Sample( string name ) => Task.Run( () => Book.LoadAsync( Path.Combine( _repositoryRoot, "samples", name ) ) ).GetAwaiter().GetResult();

    private byte[] SampleBytes( string name ) => File.ReadAllBytes( Path.Combine( _repositoryRoot, "samples", name ) );

    /// <summary>Registers the scripted services with this test's directory.</summary>
    private void Scripted( IServiceCollection services ) => ScriptedServices.Register( services, TempDirectory );

    private StudioRuntime ScriptedRuntime( ReviewAnalysis? analysis = null, string? configurationDirectory = null ) => StudioRuntime.Create( analysis, configurationDirectory, Scripted );

    // #647: change the edition before creating any controls. Each scenario still starts in a live editing session.
    private StudioWindow OpenComposedStudio( Action<IServiceCollection> configure )
    {
        var runtime = StudioRuntime.Create( configure: services =>
        {
            Scripted( services );
            configure( services );
        } );
        var studio = Track( new StudioWindow( runtime, "edit" ) );
        studio.Show();
        Pump( studio.LoadDemoLiveAsync() );
        return studio;
    }

    private StudioWindow OpenStudio( string screen = "compare" )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime(), screen ) );
        studio.Show();
        return studio;
    }

    private static void ChangeProfile( StudioWindow studio, Func<ValidationProfile, ValidationProfile> change ) => studio.Session.ChangeValidationProfile( change( studio.Session.Project.Profile ) );

    private static IReadOnlySet<string> Without( IReadOnlySet<string> names, string name ) => ValidationProfile.Set( names.Where( item => item != name ) );

    private static IReadOnlySet<string> With( IReadOnlySet<string> names, string name ) => ValidationProfile.Set( names.Append( name ) );

    // Shared by the link, image and language editing tests, which each change the profile while their dialog is open: one
    // owner for allowing one more attribute, required by the duplicate-code gate (scripts/check_clones.py).
    private static void AllowAttribute( StudioWindow studio, string attribute ) => ChangeProfile( studio, profile => profile with
    {
        AllowedAttributes = With( profile.AllowedAttributes, attribute )
    } );

    /// <summary>
    /// Runs each command and waits until the window is idle (TD-87, #640): the command returned and every operation the status
    /// bar reports has ended. A check of an intermediate state starts the command with <c>ExecuteAsync</c> instead.
    /// An identifier without a handler fails at once: "Content commands follow both books, PDF focus and the return to
    /// editing" ran the unregistered "edit" as a silent no-op instead of returning to editing.
    /// </summary>
    private static void Execute( StudioWindow studio, params string[] commands )
    {
        foreach ( var command in commands )
        {
            Check( studio.HandlesCommand( command ), $"No handler is registered for the command {command}" );
            Pump( studio.ExecuteAsync( command ) );
            Pump( studio.WhenIdleAsync() );
        }
    }

    /// <summary>Drafts a paragraph at the end of the Revision's book.xhtml in the source editor; returns the buffer, its draft and the committed book's bytes.</summary>
    private static ( SourceBuffer Buffer, string Draft, Dictionary<string, byte[]> Baseline ) DraftParagraph( StudioWindow studio, string text )
    {
        Execute( studio, "view-code" );
        var buffer = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
        var draft = buffer.Draft.Replace( "</body>", $"<p>{text}</p></body>", StringComparison.Ordinal );
        studio.Session.UpdateDraft( buffer, draft );
        return ( buffer, draft, Snapshot( studio.Session.Project.After! ) );
    }

    /// <summary>Replaces a text in the draft of a Revision resource, as typing in its source would; returns the buffer.</summary>
    private static SourceBuffer RewriteDraft( StudioWindow studio, string path, string from, string to )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( from, to, StringComparison.Ordinal ) );
        return buffer;
    }

    // Shared by the link, table, list and paragraph formatting workflows: one owner for opening the Revision draft an
    // edit produced and checking that it is modified and valid, with the caller's further condition in the same check,
    // required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static SourceBuffer ModifiedValidDraft( StudioWindow studio, string path, Func<bool>? alsoHolds = null )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        Check( buffer is { Modified: true, Error: null } && ( alsoHolds is null || alsoHolds() ) );
        return buffer;
    }

    /// <summary>Closes a read-only dialog and its session after checking that the draft and the committed book are what they were.</summary>
    private static void CloseKeepingDraft( StudioWindow studio, Window dialog, SourceBuffer buffer, string draft, Dictionary<string, byte[]> baseline, string message )
    {
        dialog.Close();
        Check( buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ), message );
        studio.CloseTestSession();
    }

    private static T Find<T>( Control owner, string name ) where T : Control => owner.FindControl<T>( name ) ?? throw new CheckFailedException( "Missing control " + name );

    private static Dictionary<string, byte[]> Snapshot( Book book ) => book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );

    private static bool Preserved( Book book, Dictionary<string, byte[]> snapshot ) => snapshot.All( pair => book.Resources[ pair.Key ].SequenceEqual( pair.Value ) );

    /// <summary>
    /// Loads a book on one side and returns it with its bytes from before the check, which the check later proves preserved.
    /// A step shared by checks of many requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private static ( Book Book, Dictionary<string, byte[]> Bytes ) LoadSnapshot( StudioWindow studio, BookSide side, Book book )
    {
        var bytes = Snapshot( book );
        Pump( studio.LoadBookAsync( side, book ) );
        return ( book, bytes );
    }

    /// <summary>
    /// Loads the sample Original and Revision; the Original and its bytes from before the check are returned. A step shared by
    /// checks of several requirements (#675 test duplication); each check states its own provenance.
    /// </summary>
    private ( Book Original, Dictionary<string, byte[]> OriginalBytes ) LoadSamples( StudioWindow studio )
    {
        var loaded = LoadSnapshot( studio, BookSide.Original, Sample( "original.html" ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        return loaded;
    }

    /// <summary>
    /// Whether both maps list the same keys with the same values in the same order. Issue #500 (TD-53): the entries are compared
    /// as tuples of their ordinal strings instead of through the reflection-based equality of the KeyValuePair struct.
    /// </summary>
    private static bool SameEntries( IEnumerable<KeyValuePair<string, string>> left, IEnumerable<KeyValuePair<string, string>> right ) =>
        left.Select( entry => ( entry.Key, entry.Value ) ).SequenceEqual( right.Select( entry => ( entry.Key, entry.Value ) ) );

    /// <summary>Parts of a project whose bytes a check requires to be unchanged.</summary>
    [ Flags ]
    private enum ProjectPart
    {
        Original = 1,
        Revision = 2,
        Pdf = 4
    }

    /// <summary>The bytes of a project's Original, Revision and PDF, captured to show later that a workflow changed none of them.</summary>
    private sealed record ProjectBytes( Dictionary<string, byte[]> Original, Dictionary<string, byte[]>? Revision, ImmutableArray<byte> Pdf )
    {
        internal static ProjectBytes Capture( StudioWindow studio )
        {
            var project = studio.Session.Project;
            return new( Snapshot( project.Before! ), project.After is { } after ? Snapshot( after ) : null, project.PdfContent );
        }

        /// <summary>Whether every captured byte of <paramref name="parts"/> is still in the studio's project.</summary>
        internal bool Preserved( StudioWindow studio, ProjectPart parts )
        {
            var project = studio.Session.Project;
            ( ProjectPart Part, Book? Book, Dictionary<string, byte[]>? Snapshot )[] books = [ ( ProjectPart.Original, project.Before, Original ), ( ProjectPart.Revision, project.After, Revision ) ];
            return books.All( entry => !parts.HasFlag( entry.Part ) || entry.Book is not null && entry.Snapshot is not null && GuiSuite.Preserved( entry.Book, entry.Snapshot ) )
                && ( !parts.HasFlag( ProjectPart.Pdf ) || Pdf.SequenceEqual( project.PdfContent ) );
        }
    }

    private static void KeyStroke( TopLevel owner, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? text )
    {
        owner.KeyPress( key, modifiers, physical, text );
        owner.KeyRelease( key, modifiers, physical, text );
        Dispatcher.UIThread.RunJobs();
    }

    private StudioWindow StartupDemo()
    {
        var studio = ( StudioWindow ) Track( App.CreateMainWindow( [ "--demo" ], Scripted ) );
        studio.Show();
        Dispatcher.UIThread.RunJobs();
        Pump( studio.StartupTask );
        return studio;
    }

    private T Find<T>( string name ) where T : Control => Find<T>( FixtureWindow, name );

    private static void Check( bool condition, string message = "Assertion failed" )
    {
        if ( !condition )
        {
            throw new CheckFailedException( message );
        }
    }

    private static IEnumerable<TreeViewItem> TreeNodes( ItemsControl parent )
    {
        foreach ( var node in parent.Items.OfType<TreeViewItem>() )
        {
            yield return node;
            foreach ( var child in TreeNodes( node ) )
            {
                yield return child;
            }
        }
    }

    /// <summary>
    /// The demo in manual three-way comparison after <paramref name="commands"/>, with the Revision book source active in
    /// <paramref name="view"/>, with that source's buffer and Code editor.
    /// </summary>
    private ( StudioWindow Studio, SourceBuffer Buffer, TextEditor Code ) StartupThreeWayRevision( string view, params string[] commands )
    {
        var studio = StartupDemo();
        Execute( studio, [ "three-way", "sync-manual", .. commands ] );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, view );
        return ( studio, studio.Session.Open( BookSide.Revision, "book.xhtml" ), studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] );
    }

    /// <summary>Drafts <paramref name="replacement"/> over the demo Revision's OCR error and returns the new draft.</summary>
    private static string ReplaceDemoError( StudioWindow studio, SourceBuffer buffer, string replacement )
    {
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", replacement ) );
        return buffer.Draft;
    }

    /// <summary>Shows the Revision book source in Code and drafts <paramref name="replacement"/> over its OCR error.</summary>
    private static ( SourceBuffer Buffer, TextEditor Code, string Draft ) DraftRevisionCode( StudioWindow studio, string replacement )
    {
        Execute( studio, "view-code" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = ReplaceDemoError( studio, buffer, replacement );
        return ( buffer, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ], draft );
    }

    /// <summary>Shows the Original source in Code, then makes the Revision source active in <paramref name="revisionView"/>.</summary>
    private static void ShowSources( StudioWindow studio, string originalPath, string revisionPath, string revisionView = "view-code" )
    {
        studio.ActivateBookSource( BookSide.Original, originalPath );
        Execute( studio, "view-code" );
        studio.ActivateBookSource( BookSide.Revision, revisionPath );
        Execute( studio, revisionView );
    }

    /// <summary>Rewrites the book's package document with <paramref name="edit"/>, which receives the package and its namespace.</summary>
    private static void EditPackage( Book book, Action<XDocument, XNamespace> edit )
    {
        var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
        edit( package, package.Root!.Name.Namespace );
        book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
    }

    /// <summary>Appends a package element with <paramref name="attributes"/> to the package's only <paramref name="parent"/>.</summary>
    private static void AppendPackageElement( Book book, string parent, string name, params ( string Name, string Value )[] attributes ) =>
        EditPackage( book,
            ( package, ns ) => package.Descendants( ns + parent ).Single().Add(
                new XElement( ns + name, attributes.Select( attribute => new XAttribute( attribute.Name, attribute.Value ) ) ) ) );

    /// <summary>Adds a resource with the text <paramref name="content"/> to the book and its manifest.</summary>
    private static void AddManifestResource( Book book, string id, string href, string mediaType, string content )
    {
        AppendPackageElement( book, "manifest", "item", ( "id", id ), ( "href", href ), ( "media-type", mediaType ) );
        book.Resources[ href ] = [ .. Encoding.UTF8.GetBytes( content ) ];
    }

    /// <summary>Adds an XHTML document with <paramref name="source"/> to the book's manifest and the end of its spine.</summary>
    private static void AddSpineDocument( Book book, string id, string href, string source )
    {
        AddManifestResource( book, id, href, "application/xhtml+xml", source );
        AppendPackageElement( book, "spine", "itemref", ( "idref", id ) );
    }

    /// <summary>Replaces the navigation document of the sample and reloads the book from its exported bytes.</summary>
    private static async Task<Book> WithNavigationAsync( Book book, string navigation )
    {
        book.Resources[ "nav.xhtml" ] = [ .. Encoding.UTF8.GetBytes( navigation ) ];
        return await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() );
    }

    private Book NavigationBook() => Task.Run( async () =>
    {
        var book = await Book.LoadAsync( Path.Combine( _repositoryRoot, "samples/revision.epub" ) );
        var paragraphs = string.Join( "\n", Enumerable.Range( 0, 45 ).Select( i => $"<p>Paragraph {i}: Enough text to place the target beyond the initial viewport.</p>" ) );
        AddSpineDocument( book, "second", "second.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body>\n<h1 id='start'>Shared title</h1>\n" + paragraphs + "\n<h2 id='target-heading'>Shared title</h2>\n<p id='target-paragraph'>Target <span id='inline-anchor'>inline anchor</span>.</p></body></html>" );
        return await WithNavigationAsync( book, "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contents</title></head><body><h1 id='toc-heading'>Contents</h1><nav id='contents'><ol><li><a href='second.xhtml#target-heading'>Second chapter</a></li></ol></nav></body></html>" );
    } ).GetAwaiter().GetResult();

    private static ( ScrollViewer Scroll, double Origin, bool Outer ) SourceViewport( TextEditor editor )
    {
        var outer = editor.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault( viewer => viewer.Content is StackPanel { Classes: var classes } && classes.Contains( "studio-resource-stack" ) );
        if ( outer?.Content is Control content )
        {
            return ( outer, editor.TranslatePoint( default, content )?.Y ?? 0, true );
        }

        var inner = editor.TextArea.GetVisualAncestors().OfType<ScrollViewer>().First( viewer => viewer.GetVisualAncestors().Contains( editor ) );
        return ( inner, 0, false );
    }

    private static double SourceScrollY( TextEditor editor )
    {
        var ( scroll, origin, outer ) = SourceViewport( editor );
        return scroll.Offset.Y - origin + ( outer ? editor.VerticalOffset : 0 );
    }

    private static void ScrollSource( TextEditor editor, double y )
    {
        var ( scroll, origin, _ ) = SourceViewport( editor );
        scroll.Offset = new( scroll.Offset.X, origin + y );
    }

    private static byte[] PdfPng( int width )
    {
        using var bitmap = new SKBitmap( width, 40 );
        using var canvas = new SKCanvas( bitmap );
        canvas.Clear( SKColors.White );
        using var encoded = bitmap.Encode( SKEncodedImageFormat.Png, 100 );
        return encoded.ToArray();
    }

    private static byte[] PdfColorPng()
    {
        using var bitmap = new SKBitmap( 4, 1 );
        bitmap.SetPixel( 0, 0, SKColors.Black );
        bitmap.SetPixel( 1, 0, SKColors.White );
        bitmap.SetPixel( 2, 0, SKColors.Red );
        bitmap.SetPixel( 3, 0, new SKColor( 100, 120, 140 ) );
        using var data = bitmap.Encode( SKEncodedImageFormat.Png, 100 );
        return data.ToArray();
    }

    private static SKColor PdfPixel( Bitmap bitmap, int x )
    {
        using var stream = new MemoryStream();
        bitmap.Save( stream, PngBitmapEncoderOptions.Default );
        using var decoded = SKBitmap.Decode( stream.ToArray() );
        return decoded.GetPixel( x, 0 );
    }

    private static void RunFind( StudioWindow studio, string query, int scope )
    {
        Execute( studio, "find" );
        Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = scope;
        Find<TextBox>( studio, "StudioFind" ).Text = query;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "find-run" );
    }

    private void Test( string name, Action body )
    {
        var filter = Environment.GetEnvironmentVariable( "BOOKPROOF_TEST_FILTER" );
        if ( !string.IsNullOrWhiteSpace( filter ) && !name.Contains( filter, StringComparison.OrdinalIgnoreCase ) )
            return;
        if ( _testDepth == 0 && !_shard.Owns( _topLevelTests ++ ) )
            return;
        _testDepth ++;
        try
        {
            using ( var scope = new GuiCase( _tempRoot ) )
            {
                _case = scope;
                body();
            }
            _passed ++;
            Console.WriteLine( "PASS " + name );
        }
        catch ( Exception error )
        {
            _failed ++;
            Console.WriteLine( "FAIL " + name + ": " + error );
        }
        finally
        {
            _testDepth --;
            _fixtureWindow = null;
            _fixtureProject = null;
            _case = null;
        }
    }

    /// <summary>How long a test waits for a UI task or state before it fails instead of hanging.</summary>
    private static readonly TimeSpan UiWaitTimeout = TimeSpan.FromSeconds( 20 );

    private static void Pump( Task task ) => Pump( () => task );

    private static void Pump( Func<Task> currentTask )
    {
        var watch = Stopwatch.StartNew();
        while ( watch.Elapsed < UiWaitTimeout )
        {
            Dispatcher.UIThread.RunJobs();
            var task = currentTask();
            if ( task.IsCompleted )
            {
                task.GetAwaiter().GetResult();
                Dispatcher.UIThread.RunJobs();
                if ( ReferenceEquals( task, currentTask() ) )
                    return;
            }
            Thread.Sleep( 1 );
        }
        throw new TimeoutException( "UI task did not complete" );
    }

    /// <summary>
    /// After an input that ran a command: waits for that command, rethrowing its failure, and then until the interface is
    /// idle, so a check does not have to know which background work the command starts (TD-87, #640). Each check states
    /// its own provenance.
    /// </summary>
    private static void PumpCommand( StudioWindow studio )
    {
        Pump( studio.CommandTask );
        Pump( studio.WhenIdleAsync() );
    }

    /// <summary>
    /// Waits until the window is idle and has finished what features do by themselves a while after an edit or a move:
    /// the position status, typing completion, live proofing, the draft review and the style pass (TD-87, #640). A
    /// follow-up that failed fails the wait. Each check states its own provenance.
    /// </summary>
    private static void Settle( StudioWindow studio )
    {
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenSettledAsync() );
        Dispatcher.UIThread.RunJobs();
    }

    private static void WaitForUi( Func<bool> ready, Func<string>? describeState = null )
    {
        var watch = Stopwatch.StartNew();
        while ( !ready() && watch.Elapsed < UiWaitTimeout )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
        if ( ready() )
            return;
        var state = describeState is null ? "" : " " + describeState();
        throw new CheckFailedException( "The expected UI state did not arrive." + state );
    }
}
