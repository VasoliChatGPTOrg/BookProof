using Vipl.BookProof.Core;

namespace Vipl.BookProof.Notes.Tests;

// #650 and #667. Preserve the original CoreSuite.FootnoteNumberingChecks cases and assertions with their owner.
internal sealed partial class NotesSuite
{
    private const string NumberingChapter = "<p xmlns:epub='http://www.idpf.org/2007/ops'>A<a id='a' epub:type='noteref' href='notes.xhtml#n1'>[<em>3</em>]</a> "
        + "B<a id='s' epub:type='noteref' href='notes.xhtml#n2'>*</a> C<a id='c' epub:type='noteref' href='notes.xhtml#n1'>7</a></p>";
    private const string NumberingSecond = "<p xmlns:epub='http://www.idpf.org/2007/ops'>D<a id='d' epub:type='noteref' href='notes.xhtml#n3'>9</a></p>";
    private const string NumberingNotes = "<div xmlns:epub='http://www.idpf.org/2007/ops'>"
        + "<aside id='n1' epub:type='footnote'><p>First</p><a epub:type='backlink' href='chapter.xhtml#a'>↩3</a><a epub:type='backlink' href='chapter.xhtml#c'>7</a></aside>"
        + "<aside id='n2' epub:type='footnote'><p>Symbol</p><a epub:type='backlink' href='chapter.xhtml#s'>back</a></aside>"
        + "<aside id='n3' epub:type='footnote'><p>Third</p><a epub:type='backlink' href='second.xhtml#d'>9</a></aside></div>";

    private async Task FootnoteNumberingChecks()
    {
        await Test( "Renumber footnotes follows spine reading order, shares a number per note, updates backlinks, keeps symbols, markup, IDs and exclusions",
            async () =>
            {
                var book = await ChapterBook( ( "chapter.xhtml", NumberingChapter ), ( "second.xhtml", NumberingSecond ), ( "notes.xhtml", NumberingNotes ) );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var sources = book.Documents.ToDictionary( document => document.Path, document => book.GetDocumentSource( document.Path ) );
                var preview = FootnoteNumbering.Preview( FootnoteCatalog.Capture( session ), new HashSet<string>() );
                Check( preview.Labels.Select( label => ( label.Current, label.Proposed ) ).SequenceEqual( [ ( "3", "1" ), ( "7", "1" ), ( "9", "2" ) ] ) && preview.Changed == 3,
                    "The preview did not number notes in reading order: " + string.Join( " ", preview.Labels.Select( label => label.Current + ">" + label.Proposed ) ) );

                var excluded = new HashSet<string> { preview.Labels[ 0 ].Key };
                var partial = FootnoteNumbering.Preview( FootnoteCatalog.Capture( session ), excluded );
                Check( partial.Labels.Select( label => label.Proposed ).SequenceEqual( [ "3", "1", "2" ] ), "An exclusion did not keep its label or still consumed a number" );

                await session.RenumberFootnotesAsync( new HashSet<string>() );
                var chapter = Source( "chapter.xhtml" );
                var notes = Source( "notes.xhtml" );
                Check( chapter.Contains( "id='a' epub:type='noteref' href='notes.xhtml#n1'>[<em>1</em>]" ) && chapter.Contains( ">*</a>" ) && chapter.Contains( "id='c' epub:type='noteref' href='notes.xhtml#n1'>1<" )
                       && Source( "second.xhtml" ).Contains( ">2</a>" ) && notes.Contains( ">↩1</a>" ) && notes.Contains( "#c'>1</a>" ) && notes.Contains( ">back</a>" ) && notes.Contains( "#d'>2</a>" ),
                    "Renumbering changed the wrong text: " + chapter + notes );
                await session.UndoAsync();
                Check( sources.All( pair => Source( pair.Key ) == pair.Value ), "One Undo did not restore every renumbered document" );

                await session.RenumberFootnotesAsync( excluded );
                Check( Source( "chapter.xhtml" ).Contains( "[<em>3</em>]" ) && Source( "notes.xhtml" ).Contains( ">↩3</a>" ), "An excluded reference or its backlink changed" );
                return;
                string Source( string path ) => session.Project.After!.GetDocumentSource( path );
            } );
    }
}
