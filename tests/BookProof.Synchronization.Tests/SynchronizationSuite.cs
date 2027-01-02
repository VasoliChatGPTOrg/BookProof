using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Projection;
using Vipl.BookProof.Synchronization.Localization;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Synchronization.Tests;

public sealed class SynchronizationSuite : BookFixtureSuite
{
    // #656 and #523. Layout scrolls must not interrupt an explicit jump or turn the follower into the leader.
    [ Fact ]
    public async Task OnlyLeaderInputChangesThePendingAlignment()
    {
        WaitingView view = new();
        using var maps = view.CreateMaps();
        using var coordinator = new SyncCoordinator( view, maps );
        coordinator.BookMoved( BookSide.Original, true, false, false );
        coordinator.BookMoved( BookSide.Revision, true, false, true );
        Assert.Empty( coordinator.Reading );
        Assert.Equal( 0, view.Cancellations );
        coordinator.BookMoved( BookSide.Revision, true, false, false );
        var pending = coordinator.Completion;
        Assert.False( pending.IsCompleted );
        Assert.True( coordinator.Reading[ BookSide.Revision ] );
        coordinator.BookMoved( BookSide.Revision, false, true, false );
        Assert.False( coordinator.Reading[ BookSide.Revision ] );
        Assert.Null( view.Ended );
        coordinator.BookMoved( BookSide.Revision, false, false, false );
        Assert.Equal( BookSide.Revision, view.Ended );
        coordinator.PdfMoved();
        Assert.Equal( SyncPanes.Pdf, view.ActiveSyncPane );
        Assert.Equal( 4, view.Cancellations );
        Assert.Same( pending, coordinator.Completion );
        coordinator.Reset();
        await pending;
        Assert.Empty( coordinator.Reading );
        Assert.Null( maps.Build );
    }

    // #656 and #523. A manual request takes precedence over a waiting scroll without losing the next locked update.
    [ Fact( DisplayName = "A manual alignment supersedes the locked interval and reports the current refusal" ) ]
    public async Task ManualAlignmentOverridesLock()
    {
        WaitingView view = new();
        using var maps = view.CreateMaps();
        using var coordinator = new SyncCoordinator( view, maps );
        Assert.True( coordinator.ShouldFollow );
        var automatic = coordinator.Start( false );
        Assert.True( !automatic.IsCompleted && !coordinator.ShouldFollow );
        view.Reason = "unavailable";
        await coordinator.Start( true );
        Assert.Equal( 1, view.Cancellations );
        await automatic;
        Assert.True( view.Last == ( view.Reason, true ) && maps.Build is null );
        view.Reason = null;
        Assert.True( coordinator.ShouldFollow );
    }

    // #649, #656 and #523. The module owns these words. A leader without a place or with an invalid draft is explained,
    // and the refused alignment neither moves another pane nor builds a map.
    [ Fact( DisplayName = "A manual alignment explains a source without a place and an invalid draft and moves nothing" ) ]
    public async Task ExplainsLeaderWithoutTarget()
    {
        const string chapter = "main.xhtml";
        WaitingView view = new();
        view.Session.SetBook( BookSide.Revision, await ChapterBook( ( chapter, "<p>Paragraph</p>" ) ) );
        var buffer = view.Session.Open( BookSide.Revision, chapter );
        using var maps = view.CreateMaps();
        using var coordinator = new SyncCoordinator( view, maps );
        await coordinator.Start( true );
        Assert.Equal( ( SynchronizationText.NoSemanticLocationInTheActiveDocumentSelectText, true ), view.Last );

        view.Session.Workspace.ViewFor( BookSide.Revision, chapter ).Position = new( BookSide.Revision, chapter, TextOffset: 1 );
        view.Session.UpdateDraft( buffer, "<p>" );
        await coordinator.Start( true );
        Assert.Equal( ( SynchronizationText.ActiveSourceDraftIsInvalidFixItBeforeAligning, true ), view.Last );
        Assert.Null( maps.Build );
    }

    // #739, "recompute alignment during edits", next to the independent files of #523: a comparison that finishes while the reader types repeats
    // the alignment of the panes, but it takes no pane from a file that the reader opened after the panes were aligned.
    [ Fact( DisplayName = "A new comparison aligns the panes again only while they show the files that were aligned" ) ]
    public async Task ComparisonRepeatsOnlyCurrentAlignment()
    {
        const string first = "first.xhtml", second = "second.xhtml";
        FollowerView follower = new();
        WaitingView view = new()
        {
            Followers = follower
        };
        follower.Session = view.Session;
        follower.Book.SetResult();
        foreach ( var side in new[] { BookSide.Original, BookSide.Revision } )
        {
            view.Session.SetBook( side, await ChapterBook( ( first, "<p id='opening'>The opening passage of the book.</p>" ), ( second, "<p>Another passage.</p>" ) ) );
            view.Session.Workspace.ActiveResources[ side ] = first;
        }
        view.Session.Workspace.ViewFor( BookSide.Revision, first ).Position = new( BookSide.Revision, first, "opening" );
        using var maps = view.CreateMaps();
        using var coordinator = new SyncCoordinator( view, maps );
        coordinator.Renew();
        Assert.True( coordinator.Completion.IsCompleted, "A comparison aligned panes that no move had aligned" );

        await coordinator.Start( true );
        Assert.Equal( first, follower.BookPosition?.Path );
        coordinator.Renew();
        Assert.False( coordinator.Completion.IsCompleted, "A comparison did not repeat the alignment" );
        coordinator.Cancel();
        await coordinator.Completion;

        view.Session.Workspace.ActiveResources[ BookSide.Original ] = second;
        coordinator.Renew();
        Assert.True( coordinator.Completion.IsCompleted, "A comparison took a pane from the file that the reader opened" );
    }

    // #656 and #523. The live Studio used to schedule these motions. Keep both in flight and
    // report success only after the slower view settles, even if the PDF finished first.
    [ Fact( DisplayName = "The plan waits for both followers and never renders an unchanged PDF page" ) ]
    public async Task AwaitsBothFollowers()
    {
        FollowerView view = new();
        SyncPlan plan = new( [ new( new( BookSide.Original, "one.xhtml" ), false ) ], 3, [] );
        ReadingPosition reading = new( new( BookSide.Revision, "two.xhtml" ), 0.25 );
        var result = plan.ApplyAsync( view, reading, CancellationToken.None );
        Assert.True( view.Session.Project.PdfPage == 3 && view.Moves is [ ( 3, true ) ] );
        Assert.True( view.BookPosition == ( "one.xhtml", 0.25, true ) );
        view.Scan.SetResult();
        Assert.False( result.IsCompleted );
        view.Book.SetResult();
        // #649. The module owns what it reports; the view only shows it.
        Assert.Equal( SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors, await result );
        Assert.Equal( SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors, await plan.ApplyAsync( view, reading, CancellationToken.None ) );
        Assert.Single( view.Moves );
        view.Session.Workspace.SmoothSync = false;
        SyncPlan next = new( [], 4, [ SyncNotice.NoOriginalAnchor, SyncNotice.NoRevisionAnchor ] );
        Assert.Equal( $"{SynchronizationText.SyncNoOriginalAnchor} · {SynchronizationText.SyncNoRevisionAnchor}", await next.ApplyAsync( view, null, CancellationToken.None ) );
        Assert.True( view.Moves is [ ( 3, true ), ( 4, false ) ] );
    }

    // #656 and #648. A book rebuild can replace the project synchronously. A later replacement
    // during animation must also prevent an obsolete success message.
    [ Fact( DisplayName = "Replacing the session while following a plan cannot move a new PDF or publish stale alignment" ) ]
    public async Task RejectsStalePlan()
    {
        SyncPlan plan = new( [], 3, [] );
        FollowerView rebuilt = new( true );
        var original = rebuilt.Session;
        rebuilt.Book.SetResult();
        rebuilt.Scan.SetResult();
        Assert.True( await plan.ApplyAsync( rebuilt, null, CancellationToken.None ) is null );
        Assert.True( !ReferenceEquals( original, rebuilt.Session ) && original.Project.PdfPage == 1 );
        Assert.True( rebuilt.Session.Project.PdfPage == 1 && rebuilt.Moves.Count == 0 );
        FollowerView moving = new();
        var result = plan.ApplyAsync( moving, null, CancellationToken.None );
        moving.Session = new();
        moving.Scan.SetResult();
        moving.Book.SetResult();
        Assert.True( await result is null && moving.Session.Project.PdfPage == 1 );
    }

    // TD-01 (docs/design/LOOP-STATUS.md) gave the plan an owner outside the window: the leader and the panes outside the group stay where
    // they are, and the scan moves only to a page that a marker or the text resolves. Moved here from GuiSuite.Synchronization (#667).
    [ Fact( DisplayName = "Sync planning skips the leader and excluded panes and moves the PDF only to a resolved scan page" ) ]
    public async Task PlansLinkedPanes()
    {
        var book = await ChapterBook( ( "first.xhtml", "<h1>Shared title</h1><p>Opening passage.</p>" ), ( "second.xhtml", "<h1>Shared title</h1><p id='target-paragraph'>Target passage.</p>" ) );
        using NavigationMap map = new( NavigationInput.Capture( book, [] ), NavigationInput.Capture( book, [] ) );
        DocumentLocation location = new( BookSide.Original, "second.xhtml", "target-paragraph" );
        var all = Plan( SyncPanes.Original, SyncPanes.All, location );
        Assert.True( all is { Targets: [ { Location: { Side: BookSide.Revision, Path: "second.xhtml" } } ], PdfPage: null, Messages.Count: 1 } );
        var books = Plan( SyncPanes.Original, SyncPanes.Original | SyncPanes.Revision, location );
        Assert.True( books is { Targets.Count: 1, PdfPage: null, Messages.Count: 0 } );
        var excluded = Plan( SyncPanes.Original, SyncPanes.Original | SyncPanes.Pdf, location );
        Assert.True( excluded is { Targets.Count: 0, Messages.Count: 1 } );
        var fromPdf = Plan( SyncPanes.Pdf, SyncPanes.All, null, PageMapping.MaximumOffset, 1 );
        Assert.True( fromPdf is { Targets.Count: 0, PdfPage: null, Messages.Count: 2 } );
        return;

        SyncPlan Plan( SyncPanes leader, SyncPanes group, DocumentLocation? from, int shownPage = 1, int pages = 0 ) =>
            SyncPlanner.Plan( map, leader, group, from, null, shownPage, new(), pages );
    }

    // #656 and #523. A second consumer shares the build, while changed PDF text or an explicit retirement replaces it.
    [ Fact( DisplayName = "Navigation reuses the map until its book or PDF inputs change" ) ]
    public async Task ReusesNavigationMap()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p>One passage</p>" ) );
        EditingSession session = new( new ReviewProject
        {
            After = book
        } );
        PdfTextLayer? layer = null;
        using NavigationMapCache maps = new( () => session, () => layer, () => false );
        var first = await maps.GetAsync( CancellationToken.None );
        var build = maps.Build;
        Assert.True( ReferenceEquals( first, await maps.GetAsync( CancellationToken.None ) ) && ReferenceEquals( build, maps.Build ) );
        layer = new( [ "One passage" ] );
        var second = await maps.GetAsync( CancellationToken.None );
        Assert.False( ReferenceEquals( first, second ) );
        var buffer = session.Open( BookSide.Revision, "one.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "One passage", "Another passage", StringComparison.Ordinal ) );
        Assert.False( ReferenceEquals( second, await maps.GetAsync( CancellationToken.None ) ) );
        maps.Retire();
        Assert.True( maps.Build is null );
    }

    // #646 and #648. The workspace retains explicit and legacy settings together. Retirement stops all later writes.
    [ Fact( DisplayName = "Modes and groups follow the active session and preserve legacy preferences" ) ]
    public async Task PreservesLegacyPreferences()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SynchronizationModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        EditingSession session = new();
        using var scope = new SessionScope<EditingSession>( factory, session );
        var sync = scope.Find<SynchronizationSession>()!;
        var state = session.Workspace;
        sync.SelectMode( SynchronizationMode.Manual );
        sync.SelectGroup( SyncPanes.Books );
        Assert.True( state is { SyncMode: SynchronizationMode.Manual, SyncScrolling: false, SyncGroup: SyncPanes.Books, FollowPdf: false } );
        sync.SelectMode( SynchronizationMode.Locked );
        sync.SelectGroup( SyncPanes.All );
        sync.ToggleSmoothing();
        Assert.True( state is { SyncMode: SynchronizationMode.Locked, SyncScrolling: true, SyncGroup: SyncPanes.All, FollowPdf: true, SmoothSync: false } );
        sync.Dispose();
        sync.SelectMode( SynchronizationMode.Manual );
        sync.SelectGroup( SyncPanes.Books );
        sync.ToggleSmoothing();
        Assert.True( state is { EffectiveSyncMode: SynchronizationMode.Locked, EffectiveSyncGroup: SyncPanes.All, SmoothSync: false } );
        Assert.True( sync.Unavailable( SyncPanes.Original, SyncPanes.All, key => key ) is not null );
    }

    // #646, #471 and #632. All menu choices have exact handlers. A refusal cannot invoke the on-demand task.
    [ Fact( DisplayName = "Each keyboard and menu action selects its own mode or pane group and manual alignment awaits completion" ) ]
    public async Task RoutesModeCommands()
    {
        SynchronizationMode? mode = null;
        SyncPanes? group = null;
        var smooth = false;
        var calls = 0;
        var reason = "busy";
        TaskCompletionSource completion = new( TaskCreationOptions.RunContinuationsAsynchronously );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        SyncCommands commands = new( selected => mode = selected, panes => group = panes );
        commands.Register( router, AlignAsync, () => reason, () => smooth = !smooth );
        foreach ( var command in SyncCommands.Alignment.Concat( SyncCommands.Scrolling ) )
        {
            Assert.True( router.HasHandler( command.Id ) && !router.HasHandler( command.Id + "-next" ) );
        }

        await router.ExecuteAsync( "sync-manual" );
        Assert.Equal( SynchronizationMode.Manual, mode );
        await router.ExecuteAsync( "sync-locked" );
        Assert.Equal( SynchronizationMode.Locked, mode );
        await router.ExecuteAsync( "sync-books" );
        Assert.Equal( SyncPanes.Books, group );
        await router.ExecuteAsync( "sync-pdf-original" );
        Assert.True( group == ( SyncPanes.Original | SyncPanes.Pdf ) );
        await router.ExecuteAsync( "sync-pdf-revision" );
        Assert.True( group == ( SyncPanes.Revision | SyncPanes.Pdf ) );
        await router.ExecuteAsync( "sync-all" );
        await router.ExecuteAsync( "sync-smooth" );
        Assert.True( group == SyncPanes.All && smooth );
        Assert.True( await router.ExecuteAsync( "sync-now" ) == reason && calls == 0 );
        reason = null;
        var request = router.ExecuteAsync( "sync-now" );
        Assert.True( calls == 1 && !request.IsCompleted );
        completion.SetResult();
        Assert.True( await request is null );
        return;
        Task AlignAsync()
        {
            calls ++;
            return completion.Task;
        }
    }

    // #646 and #477. Re-evaluate the leader, open panes and localized refusal each time the user changes a group.
    [ Fact( DisplayName = "Only visible selected peers can follow the active pane" ) ]
    public async Task ChecksVisiblePeers()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SynchronizationModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var book = await ChapterBook( ( "main.xhtml", "<p>Paragraph</p>" ) );
        EditingSession session = new();
        session.SetBook( BookSide.Revision, book );
        using var scope = new SessionScope<EditingSession>( factory, session );
        var sync = scope.Find<SynchronizationSession>()!;
        sync.SelectGroup( SyncPanes.Revision | SyncPanes.Pdf );
        Assert.Equal( "sr TheActivePaneIsOutsideTheVisibleSynchronizationGroup", sync.Unavailable( SyncPanes.Original, SyncPanes.All, key => "sr " + key ) );
        Assert.Equal( "ShowAndLoadAtLeastTwoSelectedSourcesTo", sync.Unavailable( SyncPanes.Revision, SyncPanes.Books, key => key ) );
        Assert.True( sync.Unavailable( SyncPanes.Revision, SyncPanes.All, key => key ) is null );
        Assert.True( sync.Unavailable( SyncPanes.Pdf, SyncPanes.All, key => key ) is null );
        sync.SelectGroup( SyncPanes.Books );
        Assert.Equal( "TheActivePaneIsOutsideTheVisibleSynchronizationGroup", sync.Unavailable( SyncPanes.Pdf, SyncPanes.All, key => key ) );
    }

    // #646 and TD-67 (#523). Keep the semantic target even when the PDF lacks a resolvable marker or text.
    [ Fact( DisplayName = "The planner reports missing targets per source without moving excluded panes" ) ]
    public async Task ReportsUnavailableTargets()
    {
        var book = await ChapterBook( ( "source.xhtml", "<p id='anchor'>One passage</p>" ) );
        var input = NavigationInput.Capture( book, [] );
        using var map = new NavigationMap( input, input );
        DocumentLocation leader = new( BookSide.Revision, "source.xhtml", "anchor" );
        var all = SyncPlanner.Plan( map, SyncPanes.Revision, SyncPanes.All, leader, null, 1, new(), 2 );
        Assert.True( all.Targets is [ { Location: { Side: BookSide.Original, Path: "source.xhtml" } } ] );
        Assert.True( all.PdfPage is null && all.Messages is [ SyncNotice.NoPdfMarker ] );
        var pair = SyncPlanner.Plan( map, SyncPanes.Pdf, SyncPanes.Pdf | SyncPanes.Revision, null, null, 1, new(), 2 );
        Assert.True( pair.Targets.Count == 0 && pair.Messages is [ SyncNotice.NoRevisionAnchor ] );
    }

    // #740: "Select a matched passage in each direction and check source page and highlighted region. For missing coordinates show page-level
    // fallback." A word of the scan leads before its page does, a caret marks its passage, and a reader who scrolls leaves the marks alone.
    [ Fact( DisplayName = "A plan from a word of the scan or from a caret marks the passage there, and says when only the page is known" ) ]
    public async Task PlansPassageOnScan()
    {
        const string first = "The first passage speaks of judgement and of taste alone.", second = "The second passage speaks of knowledge and of reason alone.";
        var input = NavigationInput.Capture( await ChapterBook( ( "one.xhtml", $"<p>{first}</p><p id='second'>{second}</p>" ) ), [] );
        using NavigationMap map = new( input, input, new( [ first + "\r\n" + second ] ) );
        var word = first.Length + 2 + second.IndexOf( "knowledge", StringComparison.Ordinal );
        var fromScan = SyncPlanner.Plan( map, SyncPanes.Pdf, SyncPanes.All, null, null, 1, new(), 1, word );
        Assert.Equal( [ BookSide.Original, BookSide.Revision ], fromScan.Targets.Select( target => target.Location.Side ) );
        Assert.All( fromScan.Targets, target => Assert.Equal( ( "second", word - first.Length - 2 ), ( target.Location.ElementId, target.Location.TextOffset ) ) );
        DocumentLocation caret = new( BookSide.Revision, "one.xhtml", "second", 4 );
        var fromCaret = SyncPlanner.Plan( map, SyncPanes.Revision, SyncPanes.All, caret, null, 1, new(), 1 );
        Assert.All( [ fromScan, fromCaret ], plan => Assert.Equal( [ new( first.Length + 2, second ) ], Assert.IsType<ScanPassage>( plan.Passage ).Lines ) );
        var fromReading = SyncPlanner.Plan( map, SyncPanes.Revision, SyncPanes.All, caret, new( caret ), 1, new(), 1 );
        Assert.Null( fromReading.Passage );
        Assert.Null( SyncPlanner.Plan( map, SyncPanes.Pdf, SyncPanes.All, null, null, 1, new(), 1 ).Passage );

        FollowerView view = new()
        {
            KnowsPlace = true
        };
        view.Book.SetResult();
        view.Scan.SetResult();
        Assert.Equal( SynchronizationText.SyncPassageMarked, await fromScan.ApplyAsync( view, null, CancellationToken.None ) );
        Assert.Equal( SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors, await fromReading.ApplyAsync( view, new( caret ), CancellationToken.None ) );
        view.KnowsPlace = false;
        Assert.Equal( SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors, await fromCaret.ApplyAsync( view, null, CancellationToken.None ) );
        await new SyncPlan( [], 2, [] ).ApplyAsync( view, null, CancellationToken.None );
        Assert.Equal( [ fromScan.Passage, fromCaret.Passage, null ], view.Marks );
    }

    private sealed class FollowerView( bool replaceOnMove = false ) : ISyncFollowers
    {
        public EditingSession Session { get; set; } = new();

        internal TaskCompletionSource Book { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal TaskCompletionSource Scan { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal List<( int Page, bool Smooth )> Moves { get; } = [];
        internal ( string Path, double Fraction, bool Reading )? BookPosition { get; private set; }

        public List<Task> MoveBooks( IReadOnlyList<NavigationTarget> targets, ReadingPosition? reading, List<string> messages, CancellationToken ct )
        {
            if ( targets is [ var target ] )
            {
                BookPosition = ( target.Location.Path, reading?.Fraction ?? 0, reading is not null );
            }

            if ( replaceOnMove )
            {
                Session = new();
            }

            return [ Book.Task ];
        }

        public Task MovePdfAsync( int page, bool smooth, CancellationToken ct )
        {
            Moves.Add( ( page, smooth ) );
            return Scan.Task;
        }

        /// <summary>The passages the plan asked to mark, null for the removal of the marks, and whether the scan knows their place.</summary>
        internal List<ScanPassage?> Marks { get; } = [];
        internal bool KnowsPlace { get; set; }

        public Task<bool> MarkPassageAsync( ScanPassage? passage, CancellationToken ct )
        {
            Marks.Add( passage );
            return Task.FromResult( KnowsPlace && passage is not null );
        }
    }

    private sealed class WaitingView : ISyncHost
    {
        public EditingSession Session { get; } = new();

        public NavigationMapCache CreateMaps() => new( () => Session, () => null, () => false );

        public SyncPanes ActiveSyncPane { get; private set; } = SyncPanes.Revision;

        public SyncPanes Visible => SyncPanes.Books;

        public int PageCount => 0;

        public int? ShownPdfText => null;

        public int Interval => Timeout.Infinite;

        public string? Reason { get; set; }
        public ( string? Message, bool Manual ) Last { get; private set; }

        public int Cancellations { get; private set; }
        public BookSide? Ended { get; private set; }

        public void CancelChangeNavigation() => Cancellations ++;

        public void EndReveal( BookSide side ) => Ended = side;

        public void ActivatePdfSource() => ActiveSyncPane = SyncPanes.Pdf;

        public string? Unavailable() => Reason;

        public void Report( string message, bool manual ) => Last = ( message, manual );
        // #656. The fake host reports every failure using the non-null exception message.
        public string Failure( Exception exception ) => exception.Message;

        // A test that lets an alignment reach the panes supplies them.
        public ISyncFollowers Followers
        {
            get => field ?? throw new InvalidOperationException();
            init;
        }
    }
}
