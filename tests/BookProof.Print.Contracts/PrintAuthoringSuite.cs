using PeachDrawing.PDF;
using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.References;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Print.Contracts;

public sealed class PrintAuthoringSuite : BookFixtureSuite
{
    // Issue #428, representative scenario 4: "Write a scholarly chapter using an actual Zotero library, generate a bibliography, and produce a portable
    // EPUB and print PDF without requiring the recipient to install BookProof or Zotero." The records have the identities and fields that the Zotero
    // provider gives (its own suite reads them from the scripted service). The chapter cites in footnotes, as Chicago notes do, and its reader
    // has only the two files: the notes, their targets and the bibliography must stand in both, and nothing may point back to Zotero.
    [ Fact( DisplayName = "A chapter written with Zotero records gives an EPUB and a PDF whose footnotes and bibliography read without BookProof or Zotero" ) ]
    public async Task WrittenChapterReachesReader()
    {
        const string chapter = "chapter.xhtml", first = "Raum ist keine empirische Vorstellung.", second = "Die Urteilskraft vermittelt.", third = "Raum kehrt wieder.";
        var token = TestContext.Current.CancellationToken;
        var session = new EditingSession( new()
        {
            After = await ChapterBook( ( chapter, $"<h1>Kapitel</h1>\n<p id='p1'>{first}</p>\n<p id='p2'>{second}</p>\n<p id='p3'>{third}</p>" ) )
        } );
        BibliographicItem[] records =
        [
            ZoteroBook( "KANT1781", "Kritik der reinen Vernunft", "Kant", "Immanuel", "1781", "Hartknoch", "Riga" ),
            ZoteroBook( "HOEFFE83", "Immanuel Kant", "Höffe", "Otfried", "1983", "Beck", "München" )
        ];
        var style = CitationStyleCatalog.Bundled.Single( option => option.Id.EndsWith( "/chicago-notes-bibliography", StringComparison.Ordinal ) );
        session.ChangeCitations( session.Project.Citations, CitationStyleCatalog.Choose( session.Project.Citations with
        {
            Items = [ .. records ]
        }, new( style, "en-US" ) ) );

        await CiteAsync( first, records[ 0 ], "19" );
        await CiteAsync( second, records[ 1 ], "42" );
        await CiteAsync( third, records[ 0 ], "51" );
        var plan = CitationRefresh.Prepare( session.Project.Citations, session.Project.After!, token );
        if ( !plan.Changes.IsEmpty )
        {
            await session.RefreshCitationsAsync( plan, token );
        }

        var bibliography = BibliographyGeneration.Prepare( CitationScope.Collect( session.Project.Citations, session.Project.After!, token ), CitationStyles.Choice( session.Project.Citations, token ), "Bibliography", ct: token );
        await session.PlaceBibliographyAsync( bibliography, BibliographyPlacement.OwnDocument, ct: token );

        // From here on there is only the file that the recipient opens.
        var received = await Book.LoadBytesAsync( "chapter.epub", await session.Project.After!.ExportBytesAsync( ct: token ), ct: token );
        var notes = BookNotes.Read( received );
        Assert.Equal( [ "1", "2", "3" ], notes.Select( note => note.Label ) );
        Assert.All( notes, note => Assert.Equal( NoteProblem.None, note.Problem ) );
        Assert.Contains( "Immanuel Kant, Kritik der reinen Vernunft (Hartknoch, 1781), 19.", notes[ 0 ].Text, StringComparison.Ordinal );
        Assert.Contains( "Otfried Höffe, Immanuel Kant (Beck, 1983), 42.", notes[ 1 ].Text, StringComparison.Ordinal );
        Assert.Contains( "Kant, Kritik der reinen Vernunft, 51.", notes[ 2 ].Text, StringComparison.Ordinal );
        Assert.DoesNotContain( "zotero", string.Concat( received.Documents.Select( document => received.GetDocumentSource( document.Path ) ) ), StringComparison.OrdinalIgnoreCase );
        var entries = received.Documents[ ^ 1 ].Dom.Body!.QuerySelectorAll( ".csl-entry" ).Select( entry => entry.TextContent ).ToArray();
        Assert.Collection( entries, entry => Assert.StartsWith( "Höffe, Otfried.", entry, StringComparison.Ordinal ), entry => Assert.StartsWith( "Kant, Immanuel.", entry, StringComparison.Ordinal ) );

        var print = await BookPrintService.RenderAsync( BookSnapshot.Capture( received, ct: token ), PrintProfileStating(), cancellationToken: token );
        var pdf = PdfPageSource.Open( [ .. print.Pdf ] );
        var pages = Enumerable.Range( 0, pdf.PageCount ).Select( page => string.Join( " ", pdf.GetText( page ).Text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ) ).ToArray();
        Assert.Contains( first, pages[ 0 ], StringComparison.Ordinal );
        Assert.Contains( "(Hartknoch, 1781), 19.", pages[ 0 ], StringComparison.Ordinal );
        Assert.Contains( "Kritik der reinen Vernunft, 51.", pages[ 0 ], StringComparison.Ordinal );
        Assert.Contains( "Kant, Immanuel. Kritik der reinen Vernunft. Hartknoch, 1781.", pages[ ^ 1 ], StringComparison.Ordinal );
        return;

        Task CiteAsync( string sentence, BibliographicItem record, string page )
        {
            var buffer = session.Open( BookSide.Revision, chapter );
            var caret = buffer.Draft.IndexOf( sentence, StringComparison.Ordinal ) + sentence.Length;
            return session.InsertCitationAsync( buffer, caret, caret, CitationPlacement.AtCaret, [ new( record.Key, "page", page ) ], session.Project.Citations, token );
        }
    }

    private static BibliographicItem ZoteroBook( string key, string title, string family, string given, string date, string publisher, string place ) => new( new( "zotero", "user:7001", key ),
        new()
        {
            Type = "book",
            Title = title,
            Date = date,
            Language = "de",
            Publisher = publisher,
            PublisherPlace = place,
            Creators = [ new( "author", family, given ) ]
        } );
}
