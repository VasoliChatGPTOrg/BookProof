using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Navigation.Tests;

internal sealed partial class NavigationSuite
{
    private static SearchSnapshot Snapshot( EditingSession session, string query )
    {
        var source = session.Open( Revision, Chapter ).Draft;
        var hits = SourceSearch.Find( [ new( Revision, Chapter, source, false ) ], query );
        return new( session, new Dictionary<BookSide, Book>
        {
            [ Revision ] = session.Project.After!
        }, hits, query, [] );
    }

    private static async Task<EditingSession> OpenRevisionAsync()
    {
        var session = new EditingSession();
        session.SetBook( Revision, await Load( "revision.epub" ) );
        return session;
    }

    // #684. Keep the original book identity and raw offsets together when the target changes.
    private static async Task<( EditingSession Session, SearchSnapshot Snapshot, SourceSearchMatch Hit )> FirstSourceHitAsync()
    {
        var session = await OpenRevisionAsync();
        var snapshot = Snapshot( session, "judgement" );
        return ( session, snapshot, snapshot.Result.Matches.First() );
    }

    private static SessionScope<EditingSession> OpenView( IServiceScopeFactory factory, EditingSession session, out FindSession participant )
    {
        SessionScope<EditingSession> scope = new( factory, session );
        participant = scope.Find<FindSession>() ?? throw new InvalidOperationException( "Navigation did not register Find" );
        return scope;
    }

    private async Task FindSessions( IServiceScopeFactory factory )
    {
        // #684. A replacement book can have the same path and bytes. A stale raw result cannot switch its editor to Code.
        await Test( "Raw search results belong to the book that supplied the source",
            async () =>
        {
            var ( session, snapshot, hit ) = await FirstSourceHitAsync();
            session.SetBook( Revision, await Load( "revision.epub" ) );
            var view = session.Workspace.ViewFor( Revision, Chapter );
            view.Editor = EditorView.Design;
            SearchMatchNavigation navigation = new( () => session, ( _, _ ) => throw new InvalidOperationException() );
            var reason = await navigation.OpenAsync( hit, snapshot.Books, _ => throw new InvalidOperationException(),
                ( _, _, _ ) => throw new InvalidOperationException() );
            Check( !string.IsNullOrWhiteSpace( reason ) && view.Editor == EditorView.Design );
        } );

        // #684. The editor can change while the shell opens a result. Never select offsets from the old source.
        await Test( "Find refuses a stale source after opening it and keeps the active pane of a rendered result",
            async () =>
        {
            var ( session, snapshot, hit ) = await FirstSourceHitAsync();
            var buffer = session.Open( Revision, Chapter );
            var view = session.Workspace.ViewFor( Revision, Chapter );
            view.Editor = EditorView.Split;
            view.ActiveSubview = EditorView.Design;
            var first = new DocumentLocation( Revision, Chapter, TextOffset: 1 );
            var selection = new DocumentSelection( first, first with
            {
                TextOffset = 2
            } );
            var rendered = hit with
            {
                Selection = selection
            };
            var selected = false;
            SearchMatchNavigation navigation = new( () => session, ( location, current ) =>
            {
                Check( current() && location == first );
                return Task.CompletedTask;
            } );
            await navigation.OpenAsync( rendered,
                snapshot.Books,
                _ => throw new InvalidOperationException(),
                ( source, range, target ) =>
            {
                Check( source == buffer && range == selection && target == view );
                selected = true;
            } );
            Check( selected && view.Selection == selection && view.ActiveSubview == EditorView.Design && view.Editor == EditorView.Split );
            selected = false;
            navigation = new( () => session,
                ( location, current ) =>
            {
                Check( location.SourceOffset == hit.Offset );
                session.UpdateDraft( buffer, buffer.Draft + "<!-- edited -->" );
                Check( !current() );
                return Task.CompletedTask;
            } );
            var message = await navigation.OpenAsync( hit, snapshot.Books, _ => selected = true, ( _, _, _ ) => throw new InvalidOperationException() );
            Check( message is null && !selected );
        } );

        // #648 and #634 (dc266caf). Omitted modules leave no pending work or replacement state in a new view.
        await Test( "A host without Navigation opens a session without a Find participant",
            async () =>
        {
            await using var host = ModuleComposition.Build( new ServiceCollection(), [] );
            using SessionScope<EditingSession> scope = new( host.GetRequiredService<IServiceScopeFactory>(), new EditingSession() );
            scope.OnChanged();
            Check( scope.Find<FindSession>() is null );
        } );

        // #648 and #634. Late completion after cancellation, retirement or a handover cannot write another view's results.
        await Test( "Superseded Find work and a retired view cannot publish even if matching ignores cancellation",
            async () =>
        {
            var session = await OpenRevisionAsync();
            using var first = OpenView( factory, session, out var find );
            using var second = OpenView( factory, session, out var peer );
            List<string> displayed = [];
            var old = Snapshot( session, "taste" );
            var current = Snapshot( session, "judgement" );
            TaskCompletionSource<SearchSnapshot?> slow = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var token = CancellationToken.None;
            find.Queue( ct =>
            {
                token = ct;
                return slow.Task;
            }, result => displayed.Add( result.Target ) );
            var pending = find.Pending;
            find.Queue( _ => Task.FromResult<SearchSnapshot?>( current ), result => displayed.Add( result.Target ) );
            await find.Pending;
            Check( token.IsCancellationRequested && ReferenceEquals( find.Current, current ) && peer.Current is null );
            slow.SetResult( old );
            await pending;
            Check( displayed.SequenceEqual( [ "judgement" ] ) && ReferenceEquals( find.Current, current ) );

            TaskCompletionSource<SearchSnapshot?> late = new( TaskCreationOptions.RunContinuationsAsynchronously );
            find.Queue( ct =>
            {
                token = ct;
                return late.Task;
            }, result => displayed.Add( result.Target ) );
            var retiring = find.Pending;
            first.Dispose();
            Check( token.IsCancellationRequested && find.Current is null );
            peer.Queue( _ => Task.FromResult<SearchSnapshot?>( old ), result => displayed.Add( result.Target ) );
            await peer.Pending;
            late.SetResult( current );
            await retiring;
            Check( displayed.SequenceEqual( [ "judgement", "taste" ] ) && ReferenceEquals( peer.Current, old ) );
        } );

        // #648. The dispatcher may still have a queued book notification while a worker returns a result for the old path.
        await Test( "An identical replacement book prevents publication even before its change notification",
            async () =>
        {
            var session = await OpenRevisionAsync();
            using var scope = OpenView( factory, session, out var find );
            var old = Snapshot( session, "judgement" );
            var displayed = false;
            TaskCompletionSource<SearchSnapshot?> gate = new( TaskCreationOptions.RunContinuationsAsynchronously );
            find.Queue( _ => gate.Task, _ => displayed = true );
            session.SetBook( Revision, await Load( "revision.epub" ) );
            gate.SetResult( old );
            await find.Pending;
            Check( !displayed && find.Current is null );
            scope.OnChanged();
            var current = Snapshot( session, "judgement" );
            find.Queue( _ => Task.FromResult<SearchSnapshot?>( current ), _ => displayed = true );
            await find.Pending;
            Check( displayed && ReferenceEquals( current, find.Current ) );

            // #648. A delayed notification must also hide a result that was displayed before replacement.
            session.SetBook( Revision, await Load( "revision.epub" ) );
            Check( find.Current is null, "Find exposed a completed result from the preceding book" );
            scope.OnChanged();
            displayed = false;
            find.Queue( _ => Task.FromResult<SearchSnapshot?>( current ), _ => displayed = true );
            await find.Pending;
            Check( !displayed && find.Current is null );
        } );

        // #648 and #647 (4f142518, 194196f7). A review decision keeps the same comparison, but new inputs retire its hits.
        await Test( "Find accepts review decisions but refuses a changed or replaced comparison across views",
            async () =>
        {
            var session = await OpenRevisionAsync();
            session.SetBook( BookSide.Original, await Load( "original.html" ) );
            using var first = OpenView( factory, session, out var find );
            using var second = OpenView( factory, session, out var peer );
            using ReviewAnalysis analysis = new();
            var project = session.Project;
            Check( SearchSnapshot.ForChanges( session, analysis, "Changes" ) is null );
            Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
            var snapshot = SearchSnapshot.ForChanges( session, analysis, "Changes" );
            var displayed = 0;
            find.Queue( _ => Task.FromResult( snapshot ), _ => displayed ++ );
            await find.Pending;
            var change = analysis.Comparison!.Changes.First();
            session.MarkReviewed( change, true );
            first.OnChanged();
            Check( displayed == 1 && ReferenceEquals( find.Current, snapshot ) && peer.Current is null );

            var settings = project.Options;
            Check( session.ChangeComparisonOptions( settings with
            {
                IncludeHidden = !settings.IncludeHidden
            } ) );
            Check( find.Current is null && SearchSnapshot.ForChanges( session, analysis, "Changes" ) is null );
            Check( session.ChangeComparisonOptions( settings ) );
            analysis.Clear();
            Check( await analysis.PrepareAsync( project, session.ChangeVersion ) );
            Check( analysis.Comparison!.Changes.First().Fingerprint == change.Fingerprint );
            peer.Queue( _ => Task.FromResult( snapshot ), _ => displayed ++ );
            await peer.Pending;
            Check( peer.Current is null && find.Current is null && displayed == 1 );
            peer.Queue( _ => Task.FromResult( SearchSnapshot.ForChanges( session, analysis, "Changes" ) ), _ => displayed ++ );
            await peer.Pending;
            Check( peer.Current is not null && displayed == 2 && !session.HasDrafts );
        } );
    }
}
