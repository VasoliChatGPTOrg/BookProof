using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Synchronization.Tests;

internal sealed class SynchronizationSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SynchronizationModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #656 and #523. A manual request takes precedence over a waiting scroll without losing the next locked update.
        await Test( "A manual alignment supersedes the locked interval and reports the current refusal",
            async () =>
        {
            WaitingView view = new();
            using NavigationMapCache maps = new( () => view.Session, () => null, () => false );
            using SyncCoordinator coordinator = new( view, maps );
            Check( coordinator.ShouldFollow );
            var automatic = coordinator.Start( false );
            Check( !automatic.IsCompleted && !coordinator.ShouldFollow );
            view.Reason = "unavailable";
            await coordinator.Start( true );
            await automatic;
            Check( view.Last == ( view.Reason, true ) && maps.Build is null );
            view.Reason = null;
            Check( coordinator.ShouldFollow );
        } );

        // #656 and #523. The live Studio used to schedule these motions. Keep both in flight and
        // report success only after the slower view settles, even if the PDF finished first.
        await Test( "The plan waits for both followers and never renders an unchanged PDF page",
            async () =>
        {
            FollowerView view = new();
            SyncPlan plan = new( [ new( new( BookSide.Original, "one.xhtml" ), false ) ], 3, [] );
            var result = plan.ApplyAsync( view, 0.25, true, CancellationToken.None );
            Check( view.Session.Project.PdfPage == 3 && view.Moves is [ ( 3, true ) ] );
            Check( view.BookPosition == ( "one.xhtml", 0.25, true ) );
            view.Scan.SetResult();
            Check( !result.IsCompleted );
            view.Book.SetResult();
            Check( await result == view.Aligned );
            Check( await plan.ApplyAsync( view, 0.25, true, CancellationToken.None ) == view.Aligned );
            Check( view.Moves.Count == 1 );
            view.Session.Workspace.SmoothSync = false;
            SyncPlan next = new( [], 4, [ SyncNotice.NoOriginalAnchor, SyncNotice.NoRevisionAnchor ] );
            Check( await next.ApplyAsync( view, 0, false, CancellationToken.None ) == "NoOriginalAnchor · NoRevisionAnchor" );
            Check( view.Moves is [ ( 3, true ), ( 4, false ) ] );
        } );

        // #656 and #648. A book rebuild can replace the project synchronously. A later replacement
        // during animation must also prevent an obsolete success message.
        await Test( "Replacing the session while following a plan cannot move a new PDF or publish stale alignment",
            async () =>
        {
            SyncPlan plan = new( [], 3, [] );
            FollowerView rebuilt = new( true );
            var original = rebuilt.Session;
            rebuilt.Book.SetResult();
            rebuilt.Scan.SetResult();
            Check( await plan.ApplyAsync( rebuilt, 0, false, CancellationToken.None ) is null );
            Check( !ReferenceEquals( original, rebuilt.Session ) && original.Project.PdfPage == 1 );
            Check( rebuilt.Session.Project.PdfPage == 1 && rebuilt.Moves.Count == 0 );

            FollowerView moving = new();
            var result = plan.ApplyAsync( moving, 0, false, CancellationToken.None );
            moving.Session = new();
            moving.Scan.SetResult();
            moving.Book.SetResult();
            Check( await result is null && moving.Session.Project.PdfPage == 1 );
        } );

        // #656 and #523. A second consumer shares the build, while changed PDF text or an explicit retirement replaces it.
        await Test( "Navigation reuses the map until its book or PDF inputs change",
            async () =>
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
            Check( ReferenceEquals( first, await maps.GetAsync( CancellationToken.None ) ) && ReferenceEquals( build, maps.Build ) );
            layer = new( [ "One passage" ] );
            var second = await maps.GetAsync( CancellationToken.None );
            Check( !ReferenceEquals( first, second ) );
            var buffer = session.Open( BookSide.Revision, "one.xhtml" );
            session.UpdateDraft( buffer, buffer.Draft.Replace( "One passage", "Another passage", StringComparison.Ordinal ) );
            Check( !ReferenceEquals( second, await maps.GetAsync( CancellationToken.None ) ) );
            maps.Retire();
            Check( maps.Build is null );
        } );

        // #646 and #648. The workspace retains explicit and legacy settings together. Retirement stops all later writes.
        await Test( "Modes and groups follow the active session and preserve legacy preferences",
            () =>
        {
            EditingSession session = new();
            using var scope = new SessionScope<EditingSession>( factory, session );
            var sync = scope.Find<SynchronizationSession>()!;
            var state = session.Workspace;
            sync.SelectMode( SynchronizationMode.Manual );
            sync.SelectGroup( SyncPanes.Books );
            Check( state is { SyncMode: SynchronizationMode.Manual, SyncScrolling: false, SyncGroup: SyncPanes.Books, FollowPdf: false } );
            sync.SelectMode( SynchronizationMode.Locked );
            sync.SelectGroup( SyncPanes.All );
            sync.ToggleSmoothing();
            Check( state is { SyncMode: SynchronizationMode.Locked, SyncScrolling: true, SyncGroup: SyncPanes.All, FollowPdf: true, SmoothSync: false } );
            sync.Dispose();
            sync.SelectMode( SynchronizationMode.Manual );
            sync.SelectGroup( SyncPanes.Books );
            sync.ToggleSmoothing();
            Check( state is { EffectiveSyncMode: SynchronizationMode.Locked, EffectiveSyncGroup: SyncPanes.All, SmoothSync: false } );
            Check( sync.Unavailable( SyncPanes.Original, SyncPanes.All, key => key ) is not null );
            return Task.CompletedTask;
        } );

        // #646, #471 and #632. All menu choices have exact handlers. A refusal cannot invoke the on-demand task.
        await Test( "Each keyboard and menu action selects its own mode or pane group and manual alignment awaits completion",
            async () =>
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
                Check( router.HasHandler( command.Id ) && !router.HasHandler( command.Id + "-next" ) );
            }

            await router.ExecuteAsync( "sync-manual" );
            Check( mode == SynchronizationMode.Manual );
            await router.ExecuteAsync( "sync-locked" );
            Check( mode == SynchronizationMode.Locked );
            await router.ExecuteAsync( "sync-books" );
            Check( group == SyncPanes.Books );
            await router.ExecuteAsync( "sync-pdf-original" );
            Check( group == ( SyncPanes.Original | SyncPanes.Pdf ) );
            await router.ExecuteAsync( "sync-pdf-revision" );
            Check( group == ( SyncPanes.Revision | SyncPanes.Pdf ) );
            await router.ExecuteAsync( "sync-all" );
            await router.ExecuteAsync( "sync-smooth" );
            Check( group == SyncPanes.All && smooth );
            Check( await router.ExecuteAsync( "sync-now" ) == reason && calls == 0 );
            reason = null;
            var request = router.ExecuteAsync( "sync-now" );
            Check( calls == 1 && !request.IsCompleted );
            completion.SetResult();
            Check( await request is null );
            return;

            Task AlignAsync()
            {
                calls ++;
                return completion.Task;
            }
        } );

        // #646 and #477. Re-evaluate the leader, open panes and localized refusal each time the user changes a group.
        await Test( "Only visible selected peers can follow the active pane",
            async () =>
        {
            var book = await ChapterBook( ( "main.xhtml", "<p>Paragraph</p>" ) );
            EditingSession session = new();
            session.SetBook( BookSide.Revision, book );
            using var scope = new SessionScope<EditingSession>( factory, session );
            var sync = scope.Find<SynchronizationSession>()!;
            sync.SelectGroup( SyncPanes.Revision | SyncPanes.Pdf );
            Check( sync.Unavailable( SyncPanes.Original, SyncPanes.All, key => "sr " + key ) == "sr TheActivePaneIsOutsideTheVisibleSynchronizationGroup" );
            Check( sync.Unavailable( SyncPanes.Revision, SyncPanes.Books, key => key ) == "ShowAndLoadAtLeastTwoSelectedSourcesTo" );
            Check( sync.Unavailable( SyncPanes.Revision, SyncPanes.All, key => key ) is null );
            Check( sync.Unavailable( SyncPanes.Pdf, SyncPanes.All, key => key ) is null );
            sync.SelectGroup( SyncPanes.Books );
            Check( sync.Unavailable( SyncPanes.Pdf, SyncPanes.All, key => key ) == "TheActivePaneIsOutsideTheVisibleSynchronizationGroup" );
        } );

        // #646 and TD-67 (#523). Keep the semantic target even when the PDF lacks a resolvable marker or text.
        await Test( "The planner reports missing targets per source without moving excluded panes",
            async () =>
        {
            var book = await ChapterBook( ( "source.xhtml", "<p id='anchor'>One passage</p>" ) );
            var input = NavigationInput.Capture( book, [] );
            using var map = new NavigationMap( input, input );
            DocumentLocation leader = new( BookSide.Revision, "source.xhtml", "anchor" );
            var all = SyncPlanner.Plan( map, SyncPanes.Revision, SyncPanes.All, leader, 1, new(), 2 );
            Check( all.Targets is [ { Location: { Side: BookSide.Original, Path: "source.xhtml" } } ] );
            Check( all.PdfPage is null && all.Messages is [ SyncNotice.NoPdfMarker ] );
            var pair = SyncPlanner.Plan( map, SyncPanes.Pdf, SyncPanes.Pdf | SyncPanes.Revision, null, 1, new(), 2 );
            Check( pair.Targets.Count == 0 && pair.Messages is [ SyncNotice.NoRevisionAnchor ] );
        } );
        return Complete();
    }

    private sealed class FollowerView( bool replaceOnMove = false ) : ISyncFollowers
    {
        public EditingSession Session { get; set; } = new();

        public string Aligned => "Aligned";

        internal TaskCompletionSource Book { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal TaskCompletionSource Scan { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal List<( int Page, bool Smooth )> Moves { get; } = [];
        internal ( string Path, double Fraction, bool Reading )? BookPosition { get; private set; }

        public string Describe( SyncNotice notice ) => notice.ToString();

        public List<Task> MoveBooks( IReadOnlyList<NavigationTarget> targets, double fraction, bool reading, List<string> messages, CancellationToken ct )
        {
            if ( targets is [ var target ] )
            {
                BookPosition = ( target.Location.Path, fraction, reading );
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
    }

    private sealed class WaitingView : ISyncHost
    {
        public EditingSession Session { get; } = new();

        public SyncPanes Active => SyncPanes.Revision;

        public SyncPanes Visible => SyncPanes.Books;

        public int PageCount => 0;

        public int Interval => Timeout.Infinite;

        public string? Reason { get; set; }
        public ( string? Message, bool Manual ) Last { get; private set; }

        public bool Reading( BookSide side ) => true;

        public string? Unavailable() => Reason;

        public ( DocumentLocation? Location, double Fraction ) Position( BookSide side, string? path, bool reading ) => throw new InvalidOperationException();

        public string Describe( SyncStatus status ) => status.ToString();

        public void Report( string message, bool manual ) => Last = ( message, manual );

        // #656. The fake host reports every failure using the non-null exception message.
        public string Failure( Exception exception ) => exception.Message;

        public ISyncFollowers Followers => throw new InvalidOperationException();
    }
}
