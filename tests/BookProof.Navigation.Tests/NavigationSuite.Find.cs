using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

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

    private static SessionScope<EditingSession> OpenView( IServiceScopeFactory factory, EditingSession session, out FindSession participant )
    {
        SessionScope<EditingSession> scope = new( factory, session );
        participant = scope.Find<FindSession>() ?? throw new InvalidOperationException( "Navigation did not register Find" );
        return scope;
    }

    private async Task FindSessions( IServiceScopeFactory factory )
    {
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

        // #159 (44c49c41) and #648. A revision replacement invalidates the inverse permanently. Unrelated edits do not.
        await Test( "Undo belongs to one view and one revision and retains subsequent typing",
            async () =>
        {
            var session = new EditingSession();
            var book = await Load( "revision.epub" );
            session.SetBook( Revision, book );
            using var first = OpenView( factory, session, out var find );
            using var second = OpenView( factory, session, out var peer );
            var original = book.GetDocumentSource( Chapter );
            var hits = Snapshot( session, "judgement" ).Result.Matches;
            var plan = session.PreviewReplacement( hits, "verdict" );
            List<bool> enabled = [];
            find.UndoChanged += () => enabled.Add( find.CanUndo );
            Check( find.ApplyReplacement( plan ) );
            Check( find.CanUndo && !peer.CanUndo && !peer.UndoReplacement() );
            var buffer = session.Open( Revision, Chapter );
            var after = buffer.Draft;
            Check( after != original && book.GetDocumentSource( Chapter ) == original );
            var typing = after + "<!-- keep this -->";
            session.UpdateDraft( buffer, typing );
            first.OnChanged();
            Check( Throws<BookOperationRefusedException>( () => find.UndoReplacement() ) );
            Check( buffer.Draft == typing && find.CanUndo );
            session.UpdateDraft( buffer, after );
            Check( find.UndoReplacement() && buffer.Draft == original && !find.CanUndo );

            Check( find.ApplyReplacement( plan ) );
            buffer.Discard();
            session.SetBook( Revision, await Load( "revision.epub" ) );
            Check( !find.CanUndo && !find.UndoReplacement() );
            first.OnChanged();
            session.SetBook( Revision, book );
            first.OnChanged();
            Check( !find.CanUndo && enabled.SequenceEqual( [ true, false, true, false ] ) );
            second.Dispose();
            Check( !peer.ApplyReplacement( plan ) && !session.HasDrafts );
        } );
    }
}
