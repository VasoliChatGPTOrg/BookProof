using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite : BookFixtureSuite
{
    // #654 and #675. The editor accepts XHTML entities but refuses a bare HTML root or an XHTML fragment.
    [ Fact ]
    public void RequiresXhtmlDocumentRoot()
    {
        SourceBuffer.ValidateXhtml( "<html xmlns='http://www.w3.org/1999/xhtml'><body>&nbsp;</body></html>" );
        Assert.Throws<InvalidDataException>( () => SourceBuffer.ValidateXhtml( "<html><body/></html>" ) );
        Assert.Throws<InvalidDataException>( () => SourceBuffer.ValidateXhtml( "<p xmlns='http://www.w3.org/1999/xhtml'/>" ) );
    }

    // #654 and #667. Check both the history operation and the full source after each transition.
    private static void AssertDraftHistory( EditingSession session, SourceBuffer buffer, string before, string after )
    {
        Assert.True( session.UndoDraft( buffer ) );
        Assert.Equal( before, buffer.Draft );
        Assert.True( session.RedoDraft( buffer ) );
        Assert.Equal( after, buffer.Draft );
    }

    private static async Task<Book> ApplyAndCheckExportAsync( EditingSession session, SourceBuffer buffer, string expected, string name )
    {
        var token = TestContext.Current.CancellationToken;
        await session.ApplyDraftsAsync( ct: token );
        var reloaded = await ReloadExportAsync( name, session.Project.After!, token );
        Assert.Equal( expected, reloaded.GetDocumentSource( buffer.Path ) );
        return reloaded;
    }

    // #13 and #667. A refused draft must leave the actual revision object in place.
    private static async Task AssertApplyRefusedAsync( EditingSession session, Book book )
    {
        await Assert.ThrowsAnyAsync<InvalidDataException>( () => session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken ) );
        Assert.Same( book, session.Project.After );
    }

    // #667. Rebuild after each edit so no projection survives a revision change.
    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
}
