using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    private static SearchSnapshot Snapshot( EditingSession session, string query )
    {
        var source = session.Open( Revision, Chapter ).Draft;
        var hits = SourceSearch.Find( [ new( Revision, Chapter, source, false ) ], query, ct: TestContext.Current.CancellationToken );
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

    // #684. A replacement book can have the same path and bytes. A stale raw result cannot switch its editor to Code.
    [ Fact( DisplayName = "Raw search results belong to the book that supplied the source" ) ]
    public async Task BindsRawHits()
    {
        var ( session, snapshot, hit ) = await FirstSourceHitAsync();
        session.SetBook( Revision, await Load( "revision.epub" ) );
        var view = session.Workspace.ViewFor( Revision, Chapter );
        view.Editor = EditorView.Design;
        SearchMatchNavigation navigation = new( () => session, ( _, _ ) => throw new InvalidOperationException() );
        var reason = await navigation.OpenAsync( hit, snapshot.Books, _ => throw new InvalidOperationException(), ( _, _, _ ) => throw new InvalidOperationException() );
        Assert.True( !string.IsNullOrWhiteSpace( reason ) && view.Editor == EditorView.Design );
    }

    // #684. The editor can change while the shell opens a result. Never select offsets from the old source.
    [ Fact( DisplayName = "Find refuses a stale source after opening it and keeps the active pane of a rendered result" ) ]
    public async Task RejectsStaleSource()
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
        ( SourceBuffer Source, DocumentSelection Range, DocumentViewState Target )? applied = null;
        SearchMatchNavigation navigation = new( () => session, ( location, current ) =>
        {
            Assert.True( current() && location == first );
            return Task.CompletedTask;
        } );
        await navigation.OpenAsync( rendered,
            snapshot.Books,
            _ => throw new InvalidOperationException(),
            ( source, range, target ) => applied = ( source, range, target ) );
        Assert.NotNull( applied );
        Assert.Same( buffer, applied.Value.Source );
        Assert.Equal( selection, applied.Value.Range );
        Assert.Same( view, applied.Value.Target );
        Assert.Equal( selection, view.Selection );
        Assert.True( view is { ActiveSubview: EditorView.Design, Editor: EditorView.Split } );
        var selected = false;
        DocumentLocation? opened = null;
        navigation = new( () => session,
            ( location, current ) =>
        {
            opened = location;
            session.UpdateDraft( buffer, buffer.Draft + "<!-- edited -->" );
            Assert.False( current() );
            return Task.CompletedTask;
        } );
        var message = await navigation.OpenAsync( hit, snapshot.Books, _ => selected = true, ( _, _, _ ) => throw new InvalidOperationException() );
        Assert.Equal( hit.Offset, opened?.SourceOffset );
        Assert.Null( message );
        Assert.False( selected );
    }

    // #648 and #634 (dc266caf). Omitted modules leave no pending work or replacement state in a new view.
    [ Fact( DisplayName = "A host without Navigation opens a session without a Find participant" ) ]
    public async Task SupportsMissingParticipant()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [] );
        using SessionScope<EditingSession> scope = new( host.GetRequiredService<IServiceScopeFactory>(), new EditingSession() );
        scope.OnChanged();
        Assert.True( scope.Find<FindSession>() is null );
    }

    // #648 and #634. Late completion after cancellation, retirement or a handover cannot write another view's results.
    [ Fact( DisplayName = "Superseded Find work and a retired view cannot publish even if matching ignores cancellation" ) ]
    public async Task RetiresSupersededSearch()
    {
        await using var host = NavigationHost();
        var factory = host.GetRequiredService<IServiceScopeFactory>();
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
        // #654. A delayed Replace All must not inherit the results of the newer query.
        var replacement = find.ResultAsync();
        find.Queue( _ => Task.FromResult<SearchSnapshot?>( current ), result => displayed.Add( result.Target ) );
        await find.Pending;
        Assert.True( token.IsCancellationRequested && ReferenceEquals( find.Current, current ) && peer.Current is null );
        slow.SetResult( old );
        await pending;
        Assert.Null( await replacement );
        Assert.Same( current, await find.ResultAsync() );
        Assert.True( displayed.SequenceEqual( [ "judgement" ] ) && ReferenceEquals( find.Current, current ) );
        TaskCompletionSource<SearchSnapshot?> late = new( TaskCreationOptions.RunContinuationsAsynchronously );
        find.Queue( ct =>
        {
            token = ct;
            return late.Task;
        }, result => displayed.Add( result.Target ) );
        var retiring = find.Pending;
        first.Dispose();
        Assert.True( token.IsCancellationRequested && find.Current is null );
        peer.Queue( _ => Task.FromResult<SearchSnapshot?>( old ), result => displayed.Add( result.Target ) );
        await peer.Pending;
        late.SetResult( current );
        await retiring;
        Assert.True( displayed.SequenceEqual( [ "judgement", "taste" ] ) && ReferenceEquals( peer.Current, old ) );
    }

    // #648. The dispatcher may still have a queued book notification while a worker returns a result for the old path.
    [ Fact( DisplayName = "An identical replacement book prevents publication even before its change notification" ) ]
    public async Task RejectsIdenticalReplacement()
    {
        await using var host = NavigationHost();
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = await OpenRevisionAsync();
        using var scope = OpenView( factory, session, out var find );
        var old = Snapshot( session, "judgement" );
        var displayed = false;
        TaskCompletionSource<SearchSnapshot?> gate = new( TaskCreationOptions.RunContinuationsAsynchronously );
        find.Queue( _ => gate.Task, _ => displayed = true );
        session.SetBook( Revision, await Load( "revision.epub" ) );
        gate.SetResult( old );
        await find.Pending;
        Assert.True( !displayed && find.Current is null );
        scope.OnChanged();
        var current = Snapshot( session, "judgement" );
        find.Queue( _ => Task.FromResult<SearchSnapshot?>( current ), _ => displayed = true );
        await find.Pending;
        Assert.True( displayed && ReferenceEquals( current, find.Current ) );
        // #648. A delayed notification must also hide a result that was displayed before replacement.
        session.SetBook( Revision, await Load( "revision.epub" ) );
        Assert.True( find.Current is null, "Find exposed a completed result from the preceding book" );
        scope.OnChanged();
        displayed = false;
        find.Queue( _ => Task.FromResult<SearchSnapshot?>( current ), _ => displayed = true );
        await find.Pending;
        Assert.True( !displayed && find.Current is null );
    }

    // #648 and #647 (4f142518, 194196f7). A review decision keeps the same comparison, but new inputs retire its hits.
    [ Fact( DisplayName = "Find accepts review decisions but refuses a changed or replaced comparison across views" ) ]
    public async Task RechecksComparisons()
    {
        await using var host = NavigationHost();
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = await OpenRevisionAsync();
        session.SetBook( BookSide.Original, await Load( "original.html" ) );
        using var first = OpenView( factory, session, out var find );
        using var second = OpenView( factory, session, out var peer );
        using ReviewAnalysis analysis = new();
        var project = session.Project;
        Assert.True( SearchSnapshot.ForChanges( session, analysis, "Changes" ) is null );
        Assert.True( await analysis.PrepareAsync( project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        var snapshot = SearchSnapshot.ForChanges( session, analysis, "Changes" );
        var displayed = 0;
        find.Queue( _ => Task.FromResult( snapshot ), _ => displayed ++ );
        await find.Pending;
        var change = analysis.Comparison!.Changes.First();
        session.MarkReviewed( change, true );
        first.OnChanged();
        Assert.True( displayed == 1 && ReferenceEquals( find.Current, snapshot ) && peer.Current is null );
        var settings = project.Options;
        Assert.True( session.ChangeComparisonOptions( settings with
        {
            IncludeHidden = !settings.IncludeHidden
        } ) );
        Assert.True( find.Current is null && SearchSnapshot.ForChanges( session, analysis, "Changes" ) is null );
        Assert.True( session.ChangeComparisonOptions( settings ) );
        analysis.Clear();
        Assert.True( await analysis.PrepareAsync( project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        Assert.True( analysis.Comparison!.Changes.First().Fingerprint == change.Fingerprint );
        peer.Queue( _ => Task.FromResult( snapshot ), _ => displayed ++ );
        await peer.Pending;
        Assert.True( peer.Current is null && find.Current is null && displayed == 1 );
        peer.Queue( _ => Task.FromResult( SearchSnapshot.ForChanges( session, analysis, "Changes" ) ), _ => displayed ++ );
        await peer.Pending;
        Assert.True( peer.Current is not null && displayed == 2 && !session.HasDrafts );
    }
}
