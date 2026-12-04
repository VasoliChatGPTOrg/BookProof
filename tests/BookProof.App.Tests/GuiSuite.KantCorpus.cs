using System.Security.Cryptography;

namespace Vipl.BookProof.App.Tests;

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

    /// <summary>Words of at least this length identify a passage on a scan page; shorter ones occur on every page.</summary>
    private const int KantCorpusWordLength = 6;

    /// <summary>A passage is the synchronized block and the blocks after it, up to this many.</summary>
    private const int KantCorpusPassageBlocks = 3;

    /// <summary>The share of a synchronized passage's words that must occur on the scan page shown beside it.</summary>
    private const double KantCorpusPageShare = .5;

    /// <summary>EPUB footnotes with at least half their four-word sequences in the intermediate HTML's running text.</summary>
    private const int KantCorpusNotesInHtml = 7;

    /// <summary>EPUB footnotes with at least a fifth of their four-word sequences there; no more may be found in it.</summary>
    private const int KantCorpusNotesPartlyInHtml = 12;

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
    private static void SaveCapture( StudioWindow studio, string name )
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

    /// <summary>Opens a corpus HTML as the Original and the final EPUB as the Revision, after checking every corpus file.</summary>
    private ( StudioWindow Studio, Book Original, Book Revision ) OpenKantCorpus( string directory, string originalName )
    {
        foreach ( var ( name, sha256 ) in KantCorpus )
        {
            var actual = Convert.ToHexStringLower( SHA256.HashData( File.ReadAllBytes( Path.Combine( directory, name ) ) ) );
            Check( actual == sha256, $"{name} is not the #215 corpus file: {actual}" );
        }

        var original = Task.Run( () => Book.LoadAsync( Path.Combine( directory, originalName ) ) ).GetAwaiter().GetResult();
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

        return ( studio, original, revision );
    }

    /// <summary>The corpus books in Compare with the scan loaded and its text layer read, both for the workspace and for the checks.</summary>
    private ( StudioWindow Studio, Book Original, Book Revision, PdfTextLayer Scan ) OpenKantCorpusWithScan( string directory, string originalName )
    {
        var ( studio, original, revision ) = OpenKantCorpus( directory, originalName );
        var pdf = File.ReadAllBytes( Path.Combine( directory, KantCorpus[ 2 ].Name ) );
        var load = studio.LoadLivePdfAsync( pdf, KantCorpus[ 2 ].Name );
        PumpCorpus( () => load );
        PumpCorpus( () => studio.PdfTextTask );
        return ( studio, original, revision, PdfTextReader.Read( [ .. pdf ], default ) );
    }

    /// <summary>The share of a passage's longer words that occur on a scan page or the pages beside it.</summary>
    private static double ScanPageShare( PdfTextLayer scan, int page, string passage )
    {
        var words = passage.Split( [ ' ', '\n', '\t', ',', '.', ';', ':' ], StringSplitOptions.RemoveEmptyEntries )
            .Where( word => word.Length >= KantCorpusWordLength )
            .Distinct()
            .ToArray();
        var nearby = string.Join( " ",
            Enumerable.Range( page - 1, 3 ).Where( index => index >= 1 && index <= scan.Pages.Length ).Select( index => scan.Pages[ index - 1 ].Replace( "\u00AD\r\n", "" ) ) );
        return words.Length == 0 ? 0 : words.Count( word => nearby.Contains( word, StringComparison.Ordinal ) ) / ( double ) words.Length;
    }

    /// <summary>The text of the Design block a book location names and the blocks after it, so a heading still has a passage of words.</summary>
    private static string BlockText( Book book, DocumentLocation location )
    {
        using var model = new DesignDocument( book.GetDocumentSource( location.Path ), book, location.Path );
        return location.BlockIndex is { } index
            ? string.Join( " ", model.Blocks.Skip( index ).Take( KantCorpusPassageBlocks ).Select( block => block.TextContent ) )
            : "";
    }

    private void KantCorpusChecks()
    {
        var directory = Environment.GetEnvironmentVariable( KantCorpusVariable );
        if ( string.IsNullOrWhiteSpace( directory ) )
            return;
        Test( "Kant corpus: the intermediate HTML and the final EPUB stay synchronized in both directions and Sync now aligns manual panes",
            () =>
        {
            var ( studio, _, revision ) = OpenKantCorpus( directory, KantCorpus[ 0 ].Name );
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

            SaveCapture( studio, "kant-compare-locked.png" );
            var leader = DesignScrollOf( studio, BookSide.Original );
            var originalBefore = leader.Offset.Y;
            ScrollCorpusPane( studio, BookSide.Revision, .15 );
            Check( studio.State.ActiveSide == BookSide.Revision && Math.Abs( leader.Offset.Y - originalBefore ) > leader.Viewport.Height,
                $"Scrolling the EPUB did not move the intermediate HTML: offset {originalBefore:0} → {leader.Offset.Y:0} from {studio.State.ViewFor( BookSide.Revision, studio.State.ReadingResources[ BookSide.Revision ] ).Reading} · {studio.GlobalStatus.Text}" );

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

        // Issue #226 (show and compare printed page breaks), on the issue #215 Kant corpus: the final EPUB opens a sheet at
        // each printed page marker, and its break changes against the intermediate HTML are their own kinds.
        Test( "Kant corpus: the final EPUB opens a sheet at each printed page marker and its break changes against the intermediate HTML are their own kinds",
            () =>
        {
            var ( studio, original, revision ) = OpenKantCorpus( directory, KantCorpus[ 0 ].Name );
            Execute( studio, "mode-compare", "sync-manual", "pages" );
            var markers = revision.Documents.Sum( document => document.Dom.All.Count( Semantics.IsPage ) );
            var flow = ( DocumentFlowPanel ) DesignScrollOf( studio, BookSide.Revision ).Content!;
            var openings = flow.PrintedMarks.DistinctBy( mark => mark.Item ).ToArray();
            Console.WriteLine( $"  Kant corpus: {markers} printed page markers, {flow.PrintedMarks.Count} placed, {flow.PageCount} sheets" );
            Check( markers > 300 && flow.PrintedMarks.Count == markers && flow.PageCount >= openings.Length && flow.PageCount <= openings.Length + 1,
                $"The EPUB was not paged at its printed page markers: {markers} markers, {flow.PrintedMarks.Count} placed, {openings.Length} opening, {flow.PageCount} sheets" );
            foreach ( var share in new[] { .3, .7 } )
            {
                var opening = openings[ ( int ) ( openings.Length * share ) ];
                var sheet = flow.SheetAt( opening.Item.TranslatePoint( default, flow )!.Value.Y );
                Check( sheet is { } index && flow.SheetLabels[ index - 1 ] == opening.Break.Label,
                    $"The sheet at {share:P0} of the EPUB does not open with printed page {opening.Break.Label}: sheet {sheet}" );
            }

            var inside = flow.PrintedMarks.Where( mark => !mark.OpensItem ).ElementAt( flow.PrintedMarks.Count( mark => !mark.OpensItem ) / 2 );
            var block = new Rect( inside.Block.TranslatePoint( default, flow )!.Value, inside.Block.Bounds.Size );
            Check( flow.BreakPosition( inside ) is { } position && position.Top >= block.Top - 1 && position.Top <= block.Bottom,
                $"Printed page {inside.Break.Label} inside a paragraph was not drawn in it: {flow.BreakPosition( inside )} in {block}" );
            var unmarked = ( DocumentFlowPanel ) DesignScrollOf( studio, BookSide.Original ).Content!;
            var originalMarkers = original.Documents.Sum( document => document.Dom.All.Count( Semantics.IsPage ) );
            Check( originalMarkers > 0 || unmarked.PageCount == 1, $"The intermediate HTML without page markers was split into {unmarked.PageCount} sheets" );

            var comparison = ComparisonEngine.Compare( original, revision, new() );
            var rows = ComparisonClassifier.Classify( comparison ).Observations;
            var breaks = rows
                .Where( row => row.Aspect is ChangeAspect.Paragraph or ChangeAspect.PageBreak )
                .GroupBy( row => row.Evidence )
                .ToDictionary( group => group.Key, group => group.Count() );
            Console.WriteLine( "  Kant corpus: break changes " + string.Join( ", ", breaks.Select( entry => $"{entry.Key} {entry.Value}" ) ) );
            Check( breaks.Keys.Any( evidence => evidence is ChangeEvidence.ParagraphMerged or ChangeEvidence.ParagraphSplit )
                && breaks.Keys.Any( evidence => evidence is ChangeEvidence.PageBreakAdded or ChangeEvidence.PageBreakMoved or ChangeEvidence.PageBreakMissing )
                && rows.Where( row => row.Aspect == ChangeAspect.Semantic ).All( row => row.Finding?.Name.StartsWith( "Page ", StringComparison.Ordinal ) != true ),
                "The corpus comparison did not report paragraph and printed page breaks as their own kinds" );

            // The EPUB makes footnotes of the notes the intermediate HTML keeps in its running text; most of its notes are
            // editorial and absent from the HTML.
            var footnotes = FootnotePairing.Of( comparison );
            var outOfText = footnotes.Count( pair => pair.Changes.HasFlag( FootnoteChange.OutOfText ) );
            var noteChanges = comparison.Changes.Count( change => comparison.AssessmentOf( change ).Aspect == ChangeAspect.Footnote );
            Console.WriteLine( $"  Kant corpus: {footnotes.Count} EPUB footnotes, {outOfText} found in the HTML running text, {noteChanges} running-text changes are moved footnotes" );
            Check( footnotes.Count == 80 && outOfText >= KantCorpusNotesInHtml && outOfText <= KantCorpusNotesPartlyInHtml && noteChanges > 0,
                $"The corpus notes kept in the HTML running text were not paired: {outOfText} of {footnotes.Count}" );
            studio.CloseTestSession();
        } );

        // The partially corrected HTML is broken from about its middle, so its scan alignment is checked before it.
        foreach ( var ( name, shares ) in new[]
        {
            ( KantCorpus[ 0 ].Name, new[] { .3 } ), ( KantCorpus[ 1 ].Name, new[] { .3, .7 } )
        } )
        {
            Test( $"Kant corpus: the scan and {name} follow each other by the scan's text layer",
                () =>
            {
                var ( studio, original, _, scan ) = OpenKantCorpusWithScan( directory, name );
                Execute( studio, "mode-compare", "three-way", "sync-pdf-original", "sync-locked" );
                foreach ( var share in shares )
                {
                    ScrollCorpusPane( studio, BookSide.Original, share );
                    var reading = studio.State.ViewFor( BookSide.Original, original.Documents[ 0 ].Path ).Reading!.Location;
                    var page = studio.Session.Project.PdfPage;
                    var found = ScanPageShare( scan, page, BlockText( original, reading ) );
                    Console.WriteLine( $"  Kant corpus: {name} at {share:P0} → scan page {page}, {found:P0} of the passage's words" );
                    Check( found >= KantCorpusPageShare, $"The scan page {page} does not show the passage at {share:P0} of {name}: {found:P0} · {studio.GlobalStatus.Text}" );
                }

                Execute( studio, "pdf-next", "pdf-next", "pdf-next" );
                PumpCorpus( () => studio.SynchronizationTask );
                var position = studio.State.ViewFor( BookSide.Original, original.Documents[ 0 ].Path ).Position!;
                var shown = studio.Session.Project.PdfPage;
                var followed = ScanPageShare( scan, shown, BlockText( original, position ) );
                Console.WriteLine( $"  Kant corpus: scan page {shown} → {name} block {position.BlockIndex}, {followed:P0} of its words on the page" );
                Check( followed >= KantCorpusPageShare, $"{name} did not follow scan page {shown}: block {position.BlockIndex}, {followed:P0} · {studio.GlobalStatus.Text}" );

                // The continuous scan follows the book to the matching page, and scrolling it leads the book in turn.
                Execute( studio, "pdf-continuous" );
                ScrollCorpusPane( studio, BookSide.Original, shares[ 0 ] + .05 );
                var column = studio.EditorHost.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-pdf-continuous" ) );
                var reached = studio.State.ViewFor( BookSide.Original, original.Documents[ 0 ].Path ).Reading!.Location;
                var continuousPage = studio.Session.Project.PdfPage;
                var shownShare = ScanPageShare( scan, continuousPage, BlockText( original, reached ) );
                var pageTop = ( ( Control ) column.Children[ continuousPage - 1 ] ).Bounds.Y;
                var viewport = column.GetVisualAncestors().OfType<ScrollViewer>().First();
                Console.WriteLine( $"  Kant corpus: continuous scan shows page {continuousPage} for {name}, {shownShare:P0}" );
                Check( shownShare >= KantCorpusPageShare && Math.Abs( viewport.Offset.Y - pageTop ) < viewport.Viewport.Height,
                    $"The continuous scan did not show page {continuousPage} for the passage: {shownShare:P0}, offset {viewport.Offset.Y} vs {pageTop}" );
                WheelOver( studio, viewport );
                viewport.Offset = new( 0, ( ( Control ) column.Children[ continuousPage + 4 ] ).Bounds.Y );
                Dispatcher.UIThread.RunJobs();
                PumpCorpus( () => studio.SynchronizationTask );
                var led = studio.State.ViewFor( BookSide.Original, original.Documents[ 0 ].Path ).Position!;
                var ledShare = ScanPageShare( scan, studio.Session.Project.PdfPage, BlockText( original, led ) );
                Console.WriteLine( $"  Kant corpus: continuous scan page {studio.Session.Project.PdfPage} → {name} block {led.BlockIndex}, {ledShare:P0}" );
                Check( studio.Session.Project.PdfPage == continuousPage + 5 && ledShare >= KantCorpusPageShare,
                    $"Scrolling the continuous scan did not lead {name}: page {studio.Session.Project.PdfPage}, {ledShare:P0} · {studio.GlobalStatus.Text}" );
                studio.CloseTestSession();
            } );
        }

        KantWorkflowChecks( directory );
    }
}
