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
        var book = await ResourceBook();
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var css = session.Open( BookSide.Revision, "theme.css" );
        var content = session.Open( BookSide.Revision, "book.xhtml" );
        const string editedCss = "/* Č exact source */\r\np { color: #123456; font-size: 22px; -vendor-rule: retained; }\r\n";
        session.UpdateDraft( css, editedCss );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var applied = session.Project.After!;
        using ( var design = new DesignDocument( applied.GetDocumentSource( content.Path ), applied, content.Path ) )
        {
            var paragraph = design.Blocks.First( element => element.LocalName == "p" );
            Assert.True( DesignDocument.Formatting( paragraph )[ "font-size" ] == "22px", "Applied CSS was absent from Design" );
        }
    }
}
