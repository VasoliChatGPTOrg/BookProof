using Vipl.BookProof.Core;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Print.Contracts;

internal sealed class PrintContractSuite : BookFixtureSuite
{
    private const string Chapter = "chapter.xhtml", Anchor = "proof", Committed = "Original", Draft = "Drafted";

    internal async Task<int> RunAsync()
    {
        // Issues #667, #446 and #596: the draft snapshot, anchored layout and PDF must work across the locked Core and Print packages.
        await Test( "Core drafts reach Print with their anchors and Core can inspect the resulting PDF",
            async () =>
        {
            var book = await OpenBookAsync();
            var before = ResourceBytes( book );
            EditingSession session = new( new()
            {
                After = book
            } );
            var buffer = session.Open( BookSide.Revision, Chapter );
            session.UpdateDraft( buffer, buffer.Draft.Replace( Committed, Draft, StringComparison.Ordinal ) );
            var version = session.ChangeVersion;

            var output = await BookPrintService.RenderAsync( await session.CaptureRevisionWithDraftsAsync(), PrintProfileStating() );
            var pages = output.Layout.Pages;
            Check( !pages.IsEmpty && pages.SelectMany( page => page.TextRuns ).Any( run =>
                run.Source is { Path: Chapter, ElementId: Anchor } && run.Text.Contains( Draft, StringComparison.Ordinal ) ),
                "Print did not preserve the Core draft and its source anchor" );

            var inspection = PrintPdfInspection.Read( output.Pdf.AsSpan() );
            Check( inspection.Pages.Length == pages.Length, "Core read a different PDF page count than Print laid out" );
            Check( SameResources( book, before ) && buffer.Modified && session.ChangeVersion == version && !session.CanUndo,
                "Printing applied the draft or changed the revision or history" );
        } );
        return Complete();
    }

    private static async Task<Book> OpenBookAsync()
    {
        const string package = "book.opf";
        Dictionary<string, string> files = new()
        {
            [ package ] = """
                <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
                  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:language>en</dc:language></metadata>
                  <manifest><item id="chapter" href="chapter.xhtml" media-type="application/xhtml+xml"/></manifest>
                  <spine><itemref idref="chapter"/></spine>
                </package>
                """,
            [ Chapter ] = $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contract</title></head><body><p id='{Anchor}'>{Committed}</p></body></html>"
        };
        return await Book.LoadBytesAsync( "print-contract.epub", await EpubBytes( package, files ) );
    }
}
