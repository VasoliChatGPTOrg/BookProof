using Vipl.BookProof.Ribbon;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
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
        Assert.True( result.CanOpen?.Invoke( session ) );
        pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var late = provider.FindAsync( session, request, 1, CancellationToken.None );
        session.SetBook( Revision, await Load( "revision.epub" ) );
        pending.SetResult( snapshot );
        Assert.True( ( await late ).Count == 0 && result.CanOpen?.Invoke( session ) == false );
        Assert.True( session is { Buffers.Count: 0, HasDrafts: false } );
    }
}
