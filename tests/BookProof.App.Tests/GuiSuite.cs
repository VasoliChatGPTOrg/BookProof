using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite : IDisposable
{
    private int passed, failed;
    private readonly string root, _tempRoot;
    private GuiCase? _case;

    private string temp => _case?.DirectoryPath ?? _tempRoot;

    private ReviewProject? _fixtureProject;
    private StudioWindow? _fixtureWindow;

    private ReviewProject project => _fixtureProject ??= new()
    {
        Before = Sample( "original.html" ),
        After = Sample( "revision.epub" )
    };

    private StudioWindow window
    {
        get
        {
            if ( _fixtureWindow is not null )
                return _fixtureWindow;
            var studio = Track( ( StudioWindow ) Vipl.BookProof.App.App.CreateMainWindow( [], Scripted ) );
            studio.Show();
            Pump( studio.LoadBookAsync( BookSide.Original, project.Before! ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, project.After! ) );
            return _fixtureWindow = studio;
        }
    }

    internal GuiSuite( string root, string temp )
    {
        this.root = root;
        _tempRoot = temp;
    }

    private T Track<T>( T window ) where T : Window => _case?.Track( window ) ?? window;

    internal int Run()
    {
        foreach ( var scenario in new[] { "startup", "ui", "thread", "task" } )
        {
            Test( "Crash report captures " + scenario + " failures in a child process", () => CrashReportChecks.Check( scenario, temp ) );
        }

        ConfigurationAndStatus();
        ValidationStatePresentation();
        SkinMetrics();
        ShellAndSources();
        RibbonMigration();
        LayoutReport();
        ReferencesRibbon();
        ImportReferencesChecks();
        HeaderLayoutPicker();
        StatusSegments();
        StartComparisonChoosesOriginal();
        DockHeaders();
        ApplicationMenuSections();
        ViewDisplayChecks();
        BookContentsPanel();
        DividerUniformTypography();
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
        RibbonIconGrid();
        RibbonIconsAndTips();
        NotesPanel();
        PinnedDocumentTabs();
        NamedLayoutsWorkflow();
        CustomWorkspaceWorkflow();
        WorkspaceDesignerWorkflow();
        TypingCompletion();
        StylesheetCompletion();
        PackageCompletion();
        ZoteroConnectionWorkflow();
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
        AccessibilityAuditChecks();
        SourceLintChecks();
        KantCorpusChecks();
        Console.WriteLine( $"\n{passed} GUI checks passed; {failed} failed." );
        return failed == 0 ? 0 : 1;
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

    private Book Sample( string name ) => Task.Run( () => Book.LoadAsync( Path.Combine( root, "samples", name ) ) ).GetAwaiter().GetResult();

    private byte[] SampleBytes( string name ) => File.ReadAllBytes( Path.Combine( root, "samples", name ) );

    /// <summary>Registers the scripted services with this test's directory.</summary>
    private void Scripted( IServiceCollection services ) => ScriptedServices.Register( services, temp );

    private StudioRuntime ScriptedRuntime( ReviewAnalysis? analysis = null, string? configurationDirectory = null ) => StudioRuntime.Create( analysis, configurationDirectory, Scripted );

    private StudioWindow OpenStudio( string screen = "compare" )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime(), screen ) );
        studio.Show();
        return studio;
    }

    private static void ChangeProfile( StudioWindow studio, Func<ValidationProfile, ValidationProfile> change ) => studio.Session.ChangeValidationProfile( change( studio.Session.Project.Profile ) );

    private static IReadOnlySet<string> Without( IReadOnlySet<string> names, string name ) => ValidationProfile.Set( names.Where( item => item != name ) );

    private static IReadOnlySet<string> With( IReadOnlySet<string> names, string name ) => ValidationProfile.Set( names.Append( name ) );

    private static void Execute( StudioWindow studio, params string[] commands )
    {
        foreach ( var command in commands )
        {
            Pump( studio.ExecuteAsync( command ) );
        }
    }

    private static T Find<T>( Control owner, string name ) where T : Control => owner.FindControl<T>( name ) ?? throw new Exception( "Missing control " + name );

    private static Dictionary<string, byte[]> Snapshot( Book book ) => book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );

    private static bool Preserved( Book book, Dictionary<string, byte[]> snapshot ) => snapshot.All( pair => book.Resources[ pair.Key ].SequenceEqual( pair.Value ) );

    private static void KeyStroke( TopLevel owner, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? text )
    {
        owner.KeyPress( key, modifiers, physical, text );
        owner.KeyRelease( key, modifiers, physical, text );
        Dispatcher.UIThread.RunJobs();
    }

    private StudioWindow StartupDemo()
    {
        var studio = ( StudioWindow ) Track( Vipl.BookProof.App.App.CreateMainWindow( [ "--demo" ], Scripted ) );
        studio.Show();
        Dispatcher.UIThread.RunJobs();
        Pump( studio.StartupTask );
        return studio;
    }

    T Find<T>( string name ) where T : Control => Find<T>( window, name );

    void Check( bool condition, string message = "Assertion failed" )
    {
        if ( !condition )
        {
            throw new Exception( message );
        }
    }

    IEnumerable<TreeViewItem> TreeNodes( ItemsControl parent )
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

    Book NavigationBook() => Task.Run( async () =>
    {
        var book = await Book.LoadAsync( Path.Combine( root, "samples/revision.epub" ) );
        var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
        var ns = package.Root!.Name.Namespace;
        package.Descendants( ns + "manifest" ).Single().Add( new System.Xml.Linq.XElement( ns + "item",
            new System.Xml.Linq.XAttribute( "id", "second" ),
            new System.Xml.Linq.XAttribute( "href", "second.xhtml" ),
            new System.Xml.Linq.XAttribute( "media-type", "application/xhtml+xml" ) ) );
        package.Descendants( ns + "spine" ).Single().Add( new System.Xml.Linq.XElement( ns + "itemref", new System.Xml.Linq.XAttribute( "idref", "second" ) ) );
        book.Resources[ book.PackagePath! ] = [ .. System.Text.Encoding.UTF8.GetBytes( package.ToString() ) ];
        var paragraphs = string.Join( "\n", Enumerable.Range( 0, 45 ).Select( i => $"<p>Paragraph {i}: Enough text to place the target beyond the initial viewport.</p>" ) );
        book.Resources[ "second.xhtml" ] = [ .. System.Text.Encoding.UTF8.GetBytes( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body>\n<h1 id='start'>Shared title</h1>\n" + paragraphs + "\n<h2 id='target-heading'>Shared title</h2>\n<p id='target-paragraph'>Target <span id='inline-anchor'>inline anchor</span>.</p></body></html>" ) ];
        book.Resources[ "nav.xhtml" ] = [ .. System.Text.Encoding.UTF8.GetBytes( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contents</title></head><body><h1 id='toc-heading'>Contents</h1><nav id='contents'><ol><li><a href='second.xhtml#target-heading'>Second chapter</a></li></ol></nav></body></html>" ) ];
        return await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() );
    } ).GetAwaiter().GetResult();

    void PumpPosition( StudioWindow studio )
    {
        for ( var i = 0; i < 20; i ++ )
        {
            var current = studio.PositionStatusTask;
            Pump( current );
            if ( ReferenceEquals( current, studio.PositionStatusTask ) )
                return;
        }
        throw new Exception( "Position status did not settle after queued view updates." );
    }

    private static ( ScrollViewer Scroll, double Origin, bool Outer ) SourceViewport( AvaloniaEdit.TextEditor editor )
    {
        var outer = editor.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault( viewer => viewer.Content is StackPanel { Classes: var classes } && classes.Contains( "studio-resource-stack" ) );
        if ( outer?.Content is Control content )
        {
            return ( outer, editor.TranslatePoint( default, content )?.Y ?? 0, true );
        }

        var inner = editor.TextArea.GetVisualAncestors().OfType<ScrollViewer>().First( viewer => viewer.GetVisualAncestors().Contains( editor ) );
        return ( inner, 0, false );
    }

    private static double SourceScrollY( AvaloniaEdit.TextEditor editor )
    {
        var ( scroll, origin, outer ) = SourceViewport( editor );
        return scroll.Offset.Y - origin + ( outer ? editor.VerticalOffset : 0 );
    }

    void ScrollSource( AvaloniaEdit.TextEditor editor, double y )
    {
        var ( scroll, origin, _ ) = SourceViewport( editor );
        scroll.Offset = new( scroll.Offset.X, origin + y );
    }

    byte[] PdfPng( int width )
    {
        using var bitmap = new SkiaSharp.SKBitmap( width, 40 );
        using var canvas = new SkiaSharp.SKCanvas( bitmap );
        canvas.Clear( SkiaSharp.SKColors.White );
        using var encoded = bitmap.Encode( SkiaSharp.SKEncodedImageFormat.Png, 100 );
        return encoded.ToArray();
    }

    byte[] PdfColorPng()
    {
        using var bitmap = new SkiaSharp.SKBitmap( 4, 1 );
        bitmap.SetPixel( 0, 0, SkiaSharp.SKColors.Black );
        bitmap.SetPixel( 1, 0, SkiaSharp.SKColors.White );
        bitmap.SetPixel( 2, 0, SkiaSharp.SKColors.Red );
        bitmap.SetPixel( 3, 0, new SkiaSharp.SKColor( 100, 120, 140 ) );
        using var data = bitmap.Encode( SkiaSharp.SKEncodedImageFormat.Png, 100 );
        return data.ToArray();
    }

    SkiaSharp.SKColor PdfPixel( Avalonia.Media.Imaging.Bitmap bitmap, int x )
    {
        using var stream = new MemoryStream();
        bitmap.Save( stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
        using var decoded = SkiaSharp.SKBitmap.Decode( stream.ToArray() );
        return decoded.GetPixel( x, 0 );
    }

    void RunFind( StudioWindow studio, string query, int scope )
    {
        Execute( studio, "find" );
        Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = scope;
        Find<TextBox>( studio, "StudioFind" ).Text = query;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "find-run" );
    }

    void Test( string name, Action body )
    {
        var filter = Environment.GetEnvironmentVariable( "BOOKPROOF_TEST_FILTER" );
        if ( !string.IsNullOrWhiteSpace( filter ) && !name.Contains( filter, StringComparison.OrdinalIgnoreCase ) )
            return;
        try
        {
            using ( var scope = new GuiCase( _tempRoot ) )
            {
                _case = scope;
                body();
            }
            passed ++;
            Console.WriteLine( "PASS " + name );
        }
        catch ( Exception error )
        {
            failed ++;
            Console.WriteLine( "FAIL " + name + ": " + error );
        }
        finally
        {
            _fixtureWindow = null;
            _fixtureProject = null;
            _case = null;
        }
    }

    static void Pump( Task task ) => Pump( () => task );

    static void Pump( Func<Task> currentTask )
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ( watch.Elapsed < TimeSpan.FromSeconds( 20 ) )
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

    void Settle( StudioWindow studio )
    {
        Dispatcher.UIThread.RunJobs();
        Pump( studio.CommandTask );
        Pump( studio.PreviewUpdateTask );
        Pump( () => studio.SynchronizationTask );
        PumpPosition( studio );
        Dispatcher.UIThread.RunJobs();
    }

    void WaitForUi( Func<bool> ready, Func<string>? describeState = null )
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ( !ready() && watch.Elapsed < TimeSpan.FromSeconds( 20 ) )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
        if ( ready() )
            return;
        var state = describeState is null ? "" : " " + describeState();
        throw new Exception( "The expected UI state did not arrive." + state );
    }
}
