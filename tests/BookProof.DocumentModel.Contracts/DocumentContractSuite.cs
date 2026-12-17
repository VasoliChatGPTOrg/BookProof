using Xunit;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.DocumentModel.Contracts;

// #643. Design source mapping and CSS inspection cases moved from Core with their owner.
public sealed partial class DocumentContractSuite : BookFixtureSuite
{
    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );

    // #13. Applying an external CSS draft must change the computed Design style.
    [ Fact ]
    public async Task AppliedStylesheetReachesDesign()
    {
        var ( _, session ) = await ResourceSessionAsync();
        var content = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( session.Open( BookSide.Revision, "theme.css" ), EditedStylesheet );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var applied = session.Project.After!;
        using ( var design = new DesignDocument( applied.GetDocumentSource( content.Path ), applied, content.Path ) )
        {
            var paragraph = design.Blocks.First( element => element.LocalName == "p" );
            Assert.True( DesignDocument.Formatting( paragraph )[ "font-size" ] == "22px", "Applied CSS was absent from Design" );
        }
    }
}
