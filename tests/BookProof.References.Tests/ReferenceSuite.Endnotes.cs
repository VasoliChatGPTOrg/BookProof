using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // Issue #687, transferred from #394's open point "Endnotes in another document" ("endnotes across resources"), on #394's rule that a
    // citation in a note is read where the text refers to that note. Protects that a citation in an endnote collected in another spine
    // document is read at its one note reference, before a later citation of the referring chapter, by the reading order, the
    // bibliography scope and Add citation numbering alike, and that an endnote with two references keeps its own place.
    [ Fact( DisplayName = "A citation in an endnote of another document is read at its note reference by the reading order, the bibliography and Add citation" ) ]
    public async Task EndnoteCitationsReadAtReference()
    {
        const string chapter = "chapter.xhtml";
        const string notes = "notes.xhtml";
        var book = await SpineBook( "endnotes.epub",
            [
                ( chapter, NotePage( "<p id='p'>Claim<a epub:type='noteref' href='notes.xhtml#n1'>1</a> and later (Petrović, 2020) text.</p>" ) ),
                ( notes, NotePage( "<section epub:type='endnotes'><aside epub:type='endnote' id='n1'><p id='e'>See (Kant, 1790).</p></aside></section>" ) )
            ] );
        var session = new EditingSession( new()
        {
            After = book
        } );
        session.ChangeCitations( session.Project.Citations, InsertionRecords() );
        var keys = RecordKeys( session );
        CitationOccurrence later = new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( chapter, "p", "(Petrović, 2020)", 17 ), [ new( keys[ 1 ] ) ] );
        CitationOccurrence endnote = new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( notes, "e", "(Kant, 1790)", 4 ), [ new( keys[ 0 ] ) ] );
        var library = CitationStyleCatalog.Choose( session.Project.Citations with
        {
            Occurrences = [ later, endnote ]
        }, BundledStyle( IeeeStyleId ) );

        var order = CitationReadingOrder.Of( library, book, TestContext.Current.CancellationToken );
        Assert.Equal( [ endnote.Id, later.Id ], order.Occurrences.Select( occurrence => occurrence.Id ) );
        Assert.Equal( [ CslItemData.IdOf( keys[ 0 ] ), CslItemData.IdOf( keys[ 1 ] ) ],
            CitationScope.Collect( library, book, ct: TestContext.Current.CancellationToken ).Items.Select( item => item.Id ) );

        // A new citation after the note reference and before the later citation is the second work cited.
        var source = book.GetDocumentSource( chapter );
        var caret = source.IndexOf( " and later", StringComparison.Ordinal );
        Assert.Equal( "[2]",
            CitationInsertion.Describe( library, book, chapter, source, caret, caret, ct: TestContext.Current.CancellationToken )
            .Preview( [ new( keys[ 2 ] ) ], ct: TestContext.Current.CancellationToken ).Text );
        var start = source.IndexOf( "Claim", StringComparison.Ordinal );
        Assert.Equal( "[1]",
            CitationInsertion.Describe( library, book, chapter, source, start, start, ct: TestContext.Current.CancellationToken )
            .Preview( [ new( keys[ 2 ] ) ], ct: TestContext.Current.CancellationToken ).Text );

        // With a second reference the note has no single place to be read at, so it stays where it is.
        var twice = await SpineBook( "endnotes.epub",
            [
                ( chapter, NotePage( "<p id='p'>Claim<a epub:type='noteref' href='notes.xhtml#n1'>1</a> and later (Petrović, 2020) text.<a epub:type='noteref' href='notes.xhtml#n1'>1</a></p>" ) ),
                ( notes, NotePage( "<section epub:type='endnotes'><aside epub:type='endnote' id='n1'><p id='e'>See (Kant, 1790).</p></aside></section>" ) )
            ] );
        Assert.Equal( [ later.Id, endnote.Id ], CitationReadingOrder.Of( library, twice, TestContext.Current.CancellationToken ).Occurrences.Select( occurrence => occurrence.Id ) );
        return;

        static string NotePage( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>t</title></head><body>\n" +
            body + "\n</body></html>";
    }
}
