using Vipl.BookProof.Core;
using Vipl.BookProof.Projects;
using Xunit;

namespace Vipl.BookProof.Ribbon.Session.Tests;

public sealed class ProviderTests
{
    // #647 and #223 (0a615f82). Providers can use the portable contract and retain their own activation check.
    [ Fact( DisplayName = "A search provider declares its target and lifetime without the ribbon renderer" ) ]
    public async Task ScopesSearchActivation()
    {
        EditingSession owner = new();
        PlaceSearchProvider files = new( SearchCategory.Files,
            ( session, request, _, _ ) =>
            Task.FromResult<IReadOnlyList<PlaceMatch>>( [ new( SearchCategory.Files, request.Query, "", new DocumentLocation( request.Side, request.Query ) )
            {
                CanOpen = current => ReferenceEquals( session, current )
            } ] ) );
        SearchRequest request = new( BookSide.Original, null, false, FindScope.LoadedBooks, false, new(), "chapter.xhtml" );
        var match = Assert.Single( await files.FindAsync( owner, request, 1, TestContext.Current.CancellationToken ) );
        Assert.True( match.Target is DocumentLocation { Side: BookSide.Original, Path: "chapter.xhtml" } );
        Assert.NotNull( match.CanOpen );
        Assert.True( match.CanOpen( owner ) );
        Assert.False( match.CanOpen( new() ) );
    }
}
