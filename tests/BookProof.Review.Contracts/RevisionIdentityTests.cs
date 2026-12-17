using Vipl.BookProof.Core;
using Vipl.BookProof.Projection;
using Vipl.BookProof.StyleEngine;

namespace Vipl.BookProof.Review.Contracts;

// #643 and #667. Preserve StyleSuite.Persistence across the style and review package boundary.
public sealed class RevisionIdentityTests : BookFixtureSuite
{
    static RevisionIdentityTests()
    {
        ManagedStyles.Register();
        ReviewEdits.Register();
    }

    [ Fact( DisplayName = "Revision input identity survives draft, style, correction and Undo transactions" ) ]
    public async Task RevisionIdentity()
    {
        var path = Path.Combine( SamplesDirectory, "revision.epub" );
        var session = new EditingSession( new ReviewProject
        {
            Before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken )
        } );
        session.SetBook( BookSide.Revision, await Book.LoadAsync( path, ct: TestContext.Current.CancellationToken ) );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Identity edit" ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.SourcePath == path );
        await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ), ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
        var comparison = ComparisonEngine.Compare( session.Project.Before!, session.Project.After, new CompareOptions(), ct: TestContext.Current.CancellationToken );
        var change = comparison.Changes.First();
        await session.ReplaceChangeAsync( comparison, change, change.BeforeText, ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After.SourcePath == path );
    }
}
