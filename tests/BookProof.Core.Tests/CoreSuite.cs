using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite : BookFixtureSuite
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

    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( SamplesDirectory, name ), TestContext.Current.CancellationToken );

    // #667. The optional real-book round trip from the Core console runner uses a private local EPUB.
    [ Fact( DisplayName = "Real Kant EPUB: 80 note references, 80 bodies, 393 page markers; lossless no-edit export" ) ]
    public async Task RealBookRoundTrip()
    {
        var path = Environment.GetEnvironmentVariable( "BOOKPROOF_KANT_EPUB" );
        Assert.SkipWhen( string.IsNullOrWhiteSpace( path ), "Set BOOKPROOF_KANT_EPUB to run the private book fixture." );
        var book = await Book.LoadAsync( path, TestContext.Current.CancellationToken );
        var inspection = Inspector.Inspect( book, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( 80, inspection.Count( item => item.Category == "Footnotes" ) );
        Assert.Equal( 393, inspection.Count( item => item.Category == "Pages" ) );
        Assert.DoesNotContain( inspection, item => item.Name == "Broken footnote reference" );
        Assert.Empty( ComparisonEngine.Compare( book, book, new CompareOptions( Scope: TextScope.All ), ct: TestContext.Current.CancellationToken ).Changes );
        var bytes = await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var reload = await Book.LoadBytesAsync( "roundtrip.epub", bytes, ct: TestContext.Current.CancellationToken );
        Assert.All( book.Resources, resource => Assert.Equal( resource.Value, reload.Resources[ resource.Key ] ) );
    }
}
