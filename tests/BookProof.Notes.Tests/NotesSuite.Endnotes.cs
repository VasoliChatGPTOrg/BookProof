using Xunit;

namespace Vipl.BookProof.Notes.Tests;

// #650 and #667. Preserve the original CoreSuite.EndnoteChecks cases and assertions with their owner.
public sealed partial class NotesSuite
{
    [ Fact( DisplayName = "Endnotes link a caret reference to a new body in another spine document with unique IDs and undo both documents together" ) ]
    public async Task InsertsEndnotes()
    {
        var ( session, chapter, notes, chapterSource, notesSource ) = await NotesSession( "<p id='bookproof-ref-1'>Alpha text</p>", "<section xmlns:epub='http://www.idpf.org/2007/ops' epub:type='endnotes'><h2>Notes</h2></section>" );
        Assert.True( SourceFootnotes.EndnoteDocument( FootnoteCatalog.Capture( session ), ct: TestContext.Current.CancellationToken ) == "notes.xhtml", "The endnotes section was not chosen" );
        var caret = chapterSource.IndexOf( "text", StringComparison.Ordinal );
        await session.InsertEndnoteAsync( chapter, caret, caret, new( "1", "Endnote body" ), "notes.xhtml", ct: TestContext.Current.CancellationToken );
        var reference = chapter.Draft;
        var body = notes.Draft;
        Assert.True( reference.Contains( "href=\"notes.xhtml#bookproof-note-1\"" ) && reference.Contains( "id=\"bookproof-ref-2\"" ) && reference.Contains( "id='bookproof-ref-1'" ), "The reference did not get a unique ID and cross-document link: " + reference );
        Assert.True( body.Contains( "epub:type=\"endnote\"" ) && body.Contains( "href=\"chapter.xhtml#bookproof-ref-2\"" ) && body.IndexOf( "Endnote body", StringComparison.Ordinal ) < body.IndexOf( "</section>", StringComparison.Ordinal ), "The endnote body was not added inside the endnotes section with its backlink: " + body );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( chapter.Draft == chapterSource && notes.Draft == notesSource, "One Undo did not restore both documents" );
    }
}
