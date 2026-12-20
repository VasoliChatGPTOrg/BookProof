using Xunit;

namespace Vipl.BookProof.Notes.Tests;

// #650 and #667. Preserve the original CoreSuite.FootnoteRemovalChecks cases and assertions with their owner.
public sealed partial class NotesSuite
{
    private const string RemovalReferences = "<p xmlns:epub='http://www.idpf.org/2007/ops'>One<a id='r1' epub:type='noteref' href='notes.xhtml#n'>1</a> two<a id='r2' epub:type='noteref' href='notes.xhtml#n'>1</a> end.</p>";
    private const string RemovalNote = "<aside xmlns:epub='http://www.idpf.org/2007/ops' id='n' epub:type='footnote'><p>Shared note</p>" + "<a epub:type='backlink' href='chapter.xhtml#r1'>back</a><a epub:type='backlink' href='chapter.xhtml#r2'>back</a></aside><p>After.</p>";

    [ Fact( DisplayName = "Remove footnote deletes a shared note's reference and its backlink, keeps the body until its last reference and undoes linked edits together" ) ]
    public async Task RemovesSharedReference()
    {
        var ( session, chapter, notes, chapterSource, notesSource ) = await NotesSession( RemovalReferences, RemovalNote );
        var first = chapterSource.IndexOf( "id='r1'", StringComparison.Ordinal );
        var preview = SourceFootnotes.DescribeRemoval( FootnoteCatalog.Capture( session ), "chapter.xhtml", first, first, ct: TestContext.Current.CancellationToken );
        Assert.True( preview is { RemovesBody: false, RemainingReferences: 1, NotePath: "notes.xhtml", Label: "1" }, "The preview did not keep a shared body" );
        await session.RemoveFootnoteAsync( chapter, first, first, ct: TestContext.Current.CancellationToken );
        Assert.True( !chapter.Draft.Contains( "r1" ) && chapter.Draft.Contains( "r2" ) && notes.Draft.Contains( "Shared note" ) && !notes.Draft.Contains( "#r1" ) && notes.Draft.Contains( "#r2" ),
            "Removing a shared reference changed the wrong links: " + notes.Draft );
        var second = chapter.Draft.IndexOf( "id='r2'", StringComparison.Ordinal );
        Assert.True( SourceFootnotes.DescribeRemoval( FootnoteCatalog.Capture( session ), "chapter.xhtml", second, second, ct: TestContext.Current.CancellationToken ) is { RemovesBody: true, Text: "Shared note" }, "The last reference did not preview the body" );
        await session.RemoveFootnoteAsync( chapter, second, second, ct: TestContext.Current.CancellationToken );
        Assert.True( !chapter.Draft.Contains( "noteref" ) && !notes.Draft.Contains( "Shared note" ) && notes.Draft.Contains( "<p>After.</p>" ), "The last removal kept the body or lost other text" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( chapter.Draft.Contains( "r2" ) && notes.Draft.Contains( "Shared note" ), "Undo did not restore reference and body together" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( chapter.Draft == chapterSource && notes.Draft == notesSource, "Undo did not restore the original sources" );
        var plain = chapterSource.IndexOf( "end.", StringComparison.Ordinal );
        var refused = false;
        try
        {
            await session.RemoveFootnoteAsync( chapter, plain, plain, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            refused = true;
        }

        Assert.True( refused && chapter.Draft == chapterSource, "A caret outside any note removed something" );
    }
}
