using System.Security.Cryptography;

internal sealed partial class GuiSuite
{
    /// <summary>
    /// The user-supplied Kant corpus of #215, identified by name and SHA-256. The files are not part of the repository; a local
    /// run names their folder in <see cref="KantCorpusVariable"/>, and without it these checks do not run.
    /// </summary>
    private static readonly ( string Name, string Sha256 )[] KantCorpus = [
        ( "kant-kritika-moci-sudjenja.html", "1fe9a30a3edb73b09d80a19f66bf34b8ebc81c726c565e11d27502bc393191e6" ),
        ( "kant-kritika-moci-sudjenja with OCR.htm", "9a28eafe1b9b7caf71a26079c77f47da8bf3cd0c13e9b95f7f74893f69a25351" ),
        ( "kant-kritika-moci-sudjenja with OCR.pdf", "9eb980dc1f86402a6e0de7849a36dd0d34ad055f28d941727e402f5f474c4065" ),
        ( "Kritika moci sudenja - Imanuel Kant.epub", "70073962474fb09e364ac4ba4d74171e4c5aad4a82b2c66eb99c5f963f7de1e7" ) ];

    private const string KantCorpusVariable = "BOOKPROOF_KANT_CORPUS";

    /// <summary>Loading and comparing the whole corpus takes longer than an ordinary GUI step may.</summary>
    private static readonly TimeSpan KantCorpusStepLimit = TimeSpan.FromMinutes( 3 );

    /// <summary>A reader's scrolls right after loading, spaced like wheel bursts; together they outlast the books' mapping.</summary>
    private const int KantCorpusScrollSteps = 8;
    private static readonly TimeSpan KantCorpusScrollInterval = TimeSpan.FromSeconds( 1 );

    /// <summary>How soon after the last scroll the other book must follow; a mapping restarted by that scroll takes longer.</summary>
    private static readonly TimeSpan KantCorpusFollowLimit = TimeSpan.FromSeconds( 5 );

    private static void PumpCorpus( Func<Task> currentTask )
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ( !currentTask().IsCompleted && watch.Elapsed < KantCorpusStepLimit )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 5 );
        }

        Pump( currentTask );
    }

    /// <summary>Saves the rendered workspace for a visual check when a capture folder is named.</summary>
    private static void SaveCorpusCapture( StudioWindow studio, string name )
    {
        var folder = Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" );
        if ( string.IsNullOrEmpty( folder ) )
            return;
        Directory.CreateDirectory( folder );
        studio.CaptureRenderedFrame()?.Save( Path.Combine( folder, name ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
    }

    private static ScrollViewer DesignScrollOf( StudioWindow studio, BookSide side ) => studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>()
        .Single( flow => flow.GetVisualDescendants().OfType<Control>().Any( control => control.Tag is DocumentLocation location && location.Side == side ) )
        .GetVisualAncestors()
        .OfType<ScrollViewer>()
        .First();

    /// <summary>Scrolls a Design pane with the wheel, as a reader does, then to a share of its height, and waits for locked synchronization.</summary>
    private static void ScrollCorpusPane( StudioWindow studio, BookSide side, double share )
    {
        var scroll = DesignScrollOf( studio, side );
        WheelOver( studio, scroll );
        Dispatcher.UIThread.RunJobs();
        scroll.Offset = new( 0, scroll.Extent.Height * share );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        PumpCorpus( () => studio.SynchronizationTask );
    }

    private void KantCorpusChecks()
    {
        var directory = Environment.GetEnvironmentVariable( KantCorpusVariable );
        if ( string.IsNullOrWhiteSpace( directory ) )
            return;
        Test( "Kant corpus: the intermediate HTML and the final EPUB stay synchronized in both directions and Sync now aligns manual panes",
            () =>
        {
            foreach ( var ( name, sha256 ) in KantCorpus )
            {
                var actual = Convert.ToHexStringLower( SHA256.HashData( File.ReadAllBytes( Path.Combine( directory, name ) ) ) );
                Check( actual == sha256, $"{name} is not the #215 corpus file: {actual}" );
            }

            var original = Task.Run( () => Book.LoadAsync( Path.Combine( directory, KantCorpus[ 0 ].Name ) ) ).GetAwaiter().GetResult();
            var revision = Task.Run( () => Book.LoadAsync( Path.Combine( directory, KantCorpus[ 3 ].Name ) ) ).GetAwaiter().GetResult();
            var studio = OpenStudio();
            foreach ( var ( side, book ) in new[]
            {
                ( BookSide.Original, original ), ( BookSide.Revision, revision )
            } )
            {
                var load = studio.LoadBookAsync( side, book );
                PumpCorpus( () => load );
            }

            Execute( studio, "mode-compare", "sync-books", "sync-locked" );
            Check( revision.Documents.Count == 18 && studio.State.ScopeFor( BookSide.Revision, revision ) == BookViewScope.EntireEpub,
                "The final EPUB did not open as one continuous book of 18 spine documents" );

            // A reader scrolls on while the books are mapped: every scroll restarts synchronization, and the map they wait
            // for must keep building, so the EPUB follows soon after the last scroll instead of after a full new mapping.
            var follower = DesignScrollOf( studio, BookSide.Revision );
            var before = follower.Offset.Y;
            var scrolling = System.Diagnostics.Stopwatch.StartNew();
            for ( var step = 1; step <= KantCorpusScrollSteps; step ++ )
            {
                var scroll = DesignScrollOf( studio, BookSide.Original );
                WheelOver( studio, scroll );
                scroll.Offset = new( 0, scroll.Extent.Height * .05 * step );
                while ( scrolling.Elapsed < KantCorpusScrollInterval * step )
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep( 5 );
                }
            }

            var lastScroll = scrolling.Elapsed;
            ScrollCorpusPane( studio, BookSide.Original, .4 );
            var followed = scrolling.Elapsed - lastScroll;
            Console.WriteLine( $"  Kant corpus: the EPUB followed {followed.TotalSeconds:0.0} s after {KantCorpusScrollSteps} scrolls over {lastScroll.TotalSeconds:0.0} s" );
            Check( followed < KantCorpusFollowLimit, $"The EPUB followed {followed.TotalSeconds:0.0} s after the last scroll instead of the already mapped position" );
            var reading = studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision );
            Check( studio.State.ActiveSide == BookSide.Original && Math.Abs( follower.Offset.Y - before ) > follower.Viewport.Height && reading is not null && reading != revision.Documents[ 0 ].Path,
                $"Scrolling the intermediate HTML did not move the EPUB: offset {before:0} → {follower.Offset.Y:0}, reading {reading} · {studio.GlobalStatus.Text}" );

            SaveCorpusCapture( studio, "kant-compare-locked.png" );
            var leader = DesignScrollOf( studio, BookSide.Original );
            var originalBefore = leader.Offset.Y;
            ScrollCorpusPane( studio, BookSide.Revision, .15 );
            Check( studio.State.ActiveSide == BookSide.Revision && Math.Abs( leader.Offset.Y - originalBefore ) > leader.Viewport.Height,
                $"Scrolling the EPUB did not move the intermediate HTML: offset {originalBefore:0} → {leader.Offset.Y:0} · {studio.GlobalStatus.Text}" );

            Execute( studio, "pages" );
            leader = DesignScrollOf( studio, BookSide.Original );
            originalBefore = leader.Offset.Y;
            ScrollCorpusPane( studio, BookSide.Revision, .6 );
            Check( Math.Abs( leader.Offset.Y - originalBefore ) > leader.Viewport.Height,
                $"Scrolling the paged EPUB did not move the paged intermediate HTML: offset {originalBefore:0} → {leader.Offset.Y:0} · {studio.GlobalStatus.Text}" );

            Execute( studio, "sync-manual" );
            originalBefore = leader.Offset.Y;
            ScrollCorpusPane( studio, BookSide.Revision, .3 );
            Check( Math.Abs( leader.Offset.Y - originalBefore ) < 1, "Manual synchronization moved the other pane without Sync now" );
            var sync = studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-divider-sync-now" ) );
            sync.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            PumpCorpus( () => studio.SynchronizationTask );
            Check( Math.Abs( leader.Offset.Y - originalBefore ) > leader.Viewport.Height, $"Sync now did not align the intermediate HTML: {studio.GlobalStatus.Text}" );
            studio.CloseTestSession();
        } );
    }
}
