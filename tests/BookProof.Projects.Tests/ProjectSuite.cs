using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite : BookFixtureSuite
{
    // #667. These scenarios verify the state after two consecutive project edits have been undone.
    private static async Task UndoTwoEditsAsync( EditingSession session )
    {
        var token = TestContext.Current.CancellationToken;
        await session.UndoAsync( ct: token );
        await session.UndoAsync( ct: token );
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

    // #650, #667. Keep the saved project available during the assertions and clean it up on failure.
    private static Task WithReopenedProjectAsync( ReviewProject project, Action<ReviewProject> verify ) =>
        WithTemporaryProjectAsync( async path => verify( await ReopenAtAsync( project, path ) ) );

    // #650 and #667. Some scenarios must reload the same archive across several editions.
    private static async Task<ReviewProject> ReopenAtAsync( ReviewProject project, string path )
    {
        var token = TestContext.Current.CancellationToken;
        await project.SaveAsync( path, cancellationToken: token );
        return await ReviewProject.LoadAsync( path, cancellationToken: token );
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
