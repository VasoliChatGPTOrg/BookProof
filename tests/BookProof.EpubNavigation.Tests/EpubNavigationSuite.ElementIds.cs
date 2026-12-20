using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

public sealed partial class EpubNavigationSuite
{
    // #643. Page markers and citations must avoid collisions with the spine, the active draft and previous allocations.
    [ Fact ]
    public async Task AllocatedIdsIncludeUncommittedChanges()
    {
        var book = await Html( "<p id='page-1'>Chapter</p>" );
        var draft = SourceXml.Read( XhtmlSource( "<p id='page-2'>Draft</p>" ), TestContext.Current.CancellationToken );
        var next = EpubElementIds.Create( book, draft );
        Assert.Equal( "page-3", next( "page" ) );
        Assert.Equal( "page-4", next( "page" ) );
        Assert.Equal( "citation-1", next( "citation" ) );
    }
}
