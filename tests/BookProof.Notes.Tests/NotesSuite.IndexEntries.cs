using Xunit;

namespace Vipl.BookProof.Notes.Tests;

// #650 and #667. Preserve the original CoreSuite.IndexEntryChecks cases and assertions with their owner.
public sealed partial class NotesSuite
{
    [ Fact( DisplayName = "Index entries mark each selected occurrence with its own ID and link repeated occurrences as numbered locators of one entry" ) ]
    public async Task LinksIndexOccurrences()
    {
        var ( session, chapter, notes, chapterSource, notesSource ) = await NotesSession( "<p>Kant wrote. Later kant again.</p>", "<p>Back matter</p>" );
        var first = chapterSource.IndexOf( "Kant", StringComparison.Ordinal );
        var target = SourceIndex.Describe( FootnoteCatalog.Capture( session ), "chapter.xhtml", first, first + 4, ct: TestContext.Current.CancellationToken );
        Assert.True( target is { IndexPath: "notes.xhtml", Term: "Kant", ExistingEntry: false }, "The index target was wrong" );
        await session.AddIndexEntryAsync( chapter, first, first + 4, "Kant", ct: TestContext.Current.CancellationToken );
        var second = chapter.Draft.IndexOf( "kant", StringComparison.Ordinal );
        Assert.True( SourceIndex.Describe( FootnoteCatalog.Capture( session ), "chapter.xhtml", second, second + 4, ct: TestContext.Current.CancellationToken ) is { ExistingEntry: true, Locators: 1 }, "The existing entry was not found" );
        await session.AddIndexEntryAsync( chapter, second, second + 4, "Kant", ct: TestContext.Current.CancellationToken );
        Assert.True( chapter.Draft.Contains( "id=\"bookproof-index-1\"" ) && chapter.Draft.Contains( "id=\"bookproof-index-2\"" ) && chapter.Draft.Contains( ">Kant</span> wrote" ), "Occurrences were not marked separately with their text: " + chapter.Draft );
        Assert.True( notes.Draft.Contains( "epub:type=\"index\"" ) && notes.Draft.Split( "epub:type=\"index-entry\"" ).Length == 2 && notes.Draft.Contains( "href=\"chapter.xhtml#bookproof-index-1\">1</a>, <a" ) && notes.Draft.Contains( "href=\"chapter.xhtml#bookproof-index-2\">2</a>" ),
            "The index did not hold one entry with two locators: " + notes.Draft );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( chapter.Draft == chapterSource && notes.Draft == notesSource, "Undo did not restore both documents" );
    }
}
