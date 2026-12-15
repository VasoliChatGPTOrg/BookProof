using PeachDrawing.PDF;
using Vipl.BookProof.Core;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintModel.TestFixtures;
using Vipl.BookProof.References;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Print.Contracts;

internal sealed class PrintContractSuite : PrintFixtureSuite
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

        // Issue #393 (portable EPUB export and paginated PDF): generated entries from actual citations retain their order and anchors.
        // Issue #667: this contract consumes the exact locked Core and Print packages; since the citation engine moved to its
        // module (#644 owner direction of 2026-12-15) the bibliography comes from the locked References package.
        await Test( "Generated bibliography survives EPUB export and lands on an anchored PDF page after the chapter",
            async () =>
        {
            const string firstTitle = "BibliographyAlder", lastTitle = "BibliographyBirch", uncitedTitle = "BibliographyCedar";
            var book = await OpenBookAsync();
            EditingSession session = new( new()
            {
                After = book
            } );
            var alder = Record( "Alder", firstTitle );
            var birch = Record( "Birch", lastTitle );
            var citation = new CitationOccurrence( new( "1265a2b5-8b54-44d6-b883-996954fbc81e" ), CitationOwnership.LinkedExisting,
                new( Chapter, Anchor, Committed ), [ new( birch.Key ), new( alder.Key ) ] );
            var originalLibrary = session.Project.Citations;
            session.ChangeCitations( originalLibrary,
                originalLibrary with
                {
                    Items = [ birch, Record( "Cedar", uncitedTitle ), alder ],
                    Occurrences = [ citation ]
                } );
            var scope = CitationScope.Collect( session.Project.Citations, book );
            var bibliography = BibliographyGeneration.Prepare( scope, new( CitationStyleCatalog.Default, "en-US" ), "Works cited" );
            var path = await session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.OwnDocument );
            var revision = session.Project.After!;
            var resources = ResourceBytes( revision );
            var reopened = await Book.LoadBytesAsync( "bibliography-export.epub", await revision.ExportBytesAsync() );
            var reopenedResources = ResourceBytes( reopened );
            Check( reopened.Documents.Select( document => document.Path ).SequenceEqual( [ Chapter, path ] ) && BibliographyGeneration.GeneratedIn( reopened ) == path,
                "The exported EPUB lost its bibliography chapter or its reading order" );
            var entries = reopened.Documents.Last().Dom.Body!.QuerySelectorAll( ".csl-entry" ).ToArray();
            Check( entries.Length == 2 && entries[ 0 ].TextContent.Contains( firstTitle, StringComparison.Ordinal ) &&
                entries[ 1 ].TextContent.Contains( lastTitle, StringComparison.Ordinal ), "The exported bibliography lost the cited entries or their order" );

            var output = await BookPrintService.RenderAsync( BookSnapshot.Capture( reopened ), PrintProfileStating() );
            var pages = output.Layout.Pages;
            Check( pages.Length == 2 && pages[ 0 ].TextRuns.Any( run => run.Source is { Path: Chapter, ElementId: Anchor } ) &&
                pages[ 1 ].TextRuns.Any( run => run.Source is { Path: var entryPath, ElementId: var entryId } && entryPath == path && entryId == entries[ 0 ].Id ),
                "The print did not start the bibliography on its own anchored page" );
            var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
            Check( pdf.PageCount == pages.Length );
            var text = pdf.GetText( 1 ).Text;
            var first = text.IndexOf( firstTitle, StringComparison.Ordinal );
            Check( first >= 0 && text.IndexOf( lastTitle, StringComparison.Ordinal ) > first && !text.Contains( uncitedTitle, StringComparison.Ordinal ) &&
                text.Contains( "Works cited", StringComparison.Ordinal ),
                "The PDF lost the heading or cited entry order, or included an uncited record" );
            Check( SameResources( revision, resources ) && SameResources( reopened, reopenedResources ), "Export or Print changed the source resources" );
        } );
        return Complete();
    }

    private static BibliographicItem Record( string author, string title ) => new( new( "local", "contract", author ), new()
    {
        Type = "book",
        Title = title,
        Creators = [ new( "author", author ) ]
    } );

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
