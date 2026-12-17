using Vipl.BookProof.Core;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    private static PlaceSearchProvider Comparisons( ReviewAnalysis review ) => DocumentPlaceProviders.Changes( review, ( change, scope ) => ( change.AfterText, scope.ToString() ) );
    // #647 and #223 (84bf36b9). A new comparison can reuse the old fingerprint even when its options changed.
    [ Fact( DisplayName = "Only the comparison that supplied a result can authorize opening it" ) ]
    public async Task ChecksComparisonIdentity()
    {
        var session = await OpenRevisionAsync();
        session.SetBook( BookSide.Original, await Load( "original.html" ) );
        using ReviewAnalysis review = new();
        var provider = Comparisons( review );
        var project = session.Project;
        var options = project.Options;
        Assert.True( ( await Find( "1792" ) ).Count == 0 );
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
        Task<IReadOnlyList<PlaceMatch>> Find( string query ) => provider.FindAsync( session, Query( query ), 1, CancellationToken.None );
    }

    // #647 and #648 (4f142518). Replacement can race matching or happen after the palette has displayed a result.
    [ Fact( DisplayName = "Text results reject a replaced book before publication and before opening identical source" ) ]
    public async Task RejectsReplacedTextResults()
    {
        var session = await OpenRevisionAsync();
        var snapshot = Snapshot( session, "judgement" );
        Assert.True( snapshot.Result.Matches.Count > 1 );
        var request = Query( "judgement" );
        TaskCompletionSource<SearchSnapshot> pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var provider = DocumentPlaceProviders.Text( ( _, _, _ ) => pending.Task, match => match.Document.Path );
        var ready = provider.FindAsync( session, request, 1, CancellationToken.None );
        pending.SetResult( snapshot );
        var result = ( await ready ).Single();
        Assert.True( result is { Category: SearchCategory.Text, Detail: Chapter } );
        Assert.True( ReferenceEquals( result.Target, snapshot.Result.Matches[ 0 ] ) && ReferenceEquals( result.SearchedBooks, snapshot.Books ) );
        Assert.True( result.CanOpen?.Invoke( session ) == true );
        pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var late = provider.FindAsync( session, request, 1, CancellationToken.None );
        session.SetBook( Revision, await Load( "revision.epub" ) );
        pending.SetResult( snapshot );
        Assert.True( ( await late ).Count == 0 && result.CanOpen?.Invoke( session ) == false );
        Assert.True( session is { Buffers.Count: 0, HasDrafts: false } );
    }
}
