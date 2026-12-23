using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Navigation;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Review.Contracts;

public sealed class ComparisonSearchTests : BookFixtureSuite
{
    // #647 and #223 (84bf36b9). A new comparison can reuse the old fingerprint even when its options changed.
    // #704. The optional provider uses the real ReviewEngine through Navigation's read-only comparison callback.
    [ Fact( DisplayName = "Only the comparison that supplied a result can authorize opening it" ) ]
    public async Task ChecksComparisonIdentity()
    {
        var session = await OpenBooksAsync();
        using ReviewAnalysis review = new();
        var services = new ServiceCollection();
        services.AddSingleton( DocumentPlaceProviders.Changes( review.CurrentComparison, ( change, scope ) => ( change.AfterText, scope.ToString() ) ) );
        await using var host = NavigationHost( services );
        var provider = host.GetServices<PlaceSearchProvider>().Single( candidate => candidate.Category == SearchCategory.Changes );
        var project = session.Project;
        var options = project.Options;
        Assert.Empty( await Find( "1792" ) );
        Assert.True( await review.PrepareAsync( project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        var revised = ( await Find( "1792" ) ).Single();
        var original = ( await Find( "1791" ) ).Single();
        Assert.True( revised.Category == SearchCategory.Changes && ReferenceEquals( original.Target, revised.Target ) );
        var change = ( TextChange ) revised.Target;
        Assert.True( revised.Title == change.AfterText && revised.Detail == options.Scope.ToString() );
        Assert.True( revised.CanOpen?.Invoke( session ) == true && !revised.CanOpen( new() ) );
        Assert.True( session.ChangeComparisonOptions( options with
        {
            IgnoreWhitespace = !options.IgnoreWhitespace
        } ) );
        Assert.True( revised.CanOpen?.Invoke( session ) == false && ( await Find( "1792" ) ).Count == 0 );
        review.Clear();
        Assert.True( session.ChangeComparisonOptions( options ) );
        Assert.True( await review.PrepareAsync( project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        var updated = ( await Find( "1792" ) ).Single();
        Assert.True( ( ( TextChange ) updated.Target ).Fingerprint == change.Fingerprint );
        Assert.True( revised.CanOpen?.Invoke( session ) == false && updated.CanOpen?.Invoke( session ) == true );
        Assert.True( session is { HasDrafts: false, Buffers.Count: 0 } );
        return;

        Task<IReadOnlyList<PlaceMatch>> Find( string query ) => provider.FindAsync( session,
            new( BookSide.Revision, null, false, FindScope.LoadedBooks, true, new(), query ), 1, CancellationToken.None );
    }

    // #648 and #647 (4f142518, 194196f7). A review decision keeps the same comparison, but new inputs retire its hits.
    [ Fact( DisplayName = "Find accepts review decisions but refuses a changed or replaced comparison across views" ) ]
    public async Task RechecksComparisons()
    {
        await using var host = NavigationHost( new() );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = await OpenBooksAsync();
        using SessionScope<EditingSession> first = new( factory, session );
        using SessionScope<EditingSession> second = new( factory, session );
        var find = first.Find<FindSession>()!;
        var peer = second.Find<FindSession>()!;
        using ReviewAnalysis analysis = new();
        var project = session.Project;
        Assert.True( SearchSnapshot.ForChanges( session, analysis.CurrentComparison, "Changes" ) is null );
        Assert.True( await analysis.PrepareAsync( project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        var snapshot = SearchSnapshot.ForChanges( session, analysis.CurrentComparison, "Changes" );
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
        Assert.True( find.Current is null && SearchSnapshot.ForChanges( session, analysis.CurrentComparison, "Changes" ) is null );
        Assert.True( session.ChangeComparisonOptions( settings ) );
        analysis.Clear();
        Assert.True( await analysis.PrepareAsync( project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        Assert.True( analysis.Comparison!.Changes.First().Fingerprint == change.Fingerprint );
        peer.Queue( _ => Task.FromResult( snapshot ), _ => displayed ++ );
        await peer.Pending;
        Assert.True( peer.Current is null && find.Current is null && displayed == 1 );
        peer.Queue( _ => Task.FromResult( SearchSnapshot.ForChanges( session, analysis.CurrentComparison, "Changes" ) ), _ => displayed ++ );
        await peer.Pending;
        Assert.True( peer.Current is not null && displayed == 2 && !session.HasDrafts );
    }

    private static ServiceProvider NavigationHost( ServiceCollection services )
    {
        services.AddSingleton<SearchText>( ( key, values ) => key + " " + string.Join( " ", values ) );
        return ModuleComposition.Build( services, [ new NavigationModule() ] );
    }

    private static async Task<EditingSession> OpenBooksAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await LoadSourceSample( "revision.epub", ct ) );
        session.SetBook( BookSide.Original, await LoadSourceSample( "original.html", ct ) );
        return session;
    }
}
