namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task IndexEntryChecks()
    {
        await Test( "Index entries mark each selected occurrence with its own ID and link repeated occurrences as numbered locators of one entry",
            async () =>
            {
                var ( session, chapter, notes, chapterSource, notesSource ) = await NotesSession( "<p>Kant wrote. Later kant again.</p>", "<p>Back matter</p>" ).ConfigureAwait( false );
                var first = chapterSource.IndexOf( "Kant", StringComparison.Ordinal );
                var target = SourceIndex.Describe( FootnoteCatalog.Capture( session ), "chapter.xhtml", first, first + 4 );
                Check( target is { IndexPath: "notes.xhtml", Term: "Kant", ExistingEntry: false }, "The index target was wrong" );
                await session.AddIndexEntryAsync( chapter, first, first + 4, "Kant" ).ConfigureAwait( false );
                var second = chapter.Draft.IndexOf( "kant", StringComparison.Ordinal );
                Check( SourceIndex.Describe( FootnoteCatalog.Capture( session ), "chapter.xhtml", second, second + 4 ) is { ExistingEntry: true, Locators: 1 }, "The existing entry was not found" );
                await session.AddIndexEntryAsync( chapter, second, second + 4, "Kant" ).ConfigureAwait( false );
                Check( chapter.Draft.Contains( "id=\"bookproof-index-1\"" ) && chapter.Draft.Contains( "id=\"bookproof-index-2\"" ) && chapter.Draft.Contains( ">Kant</span> wrote" ),
                    "Occurrences were not marked separately with their text: " + chapter.Draft );
                Check( notes.Draft.Contains( "epub:type=\"index\"" ) && notes.Draft.Split( "epub:type=\"index-entry\"" ).Length == 2
                                                                     && notes.Draft.Contains( "href=\"chapter.xhtml#bookproof-index-1\">1</a>, <a" ) && notes.Draft.Contains( "href=\"chapter.xhtml#bookproof-index-2\">2</a>" ),
                    "The index did not hold one entry with two locators: " + notes.Draft );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( chapter.Draft == chapterSource && notes.Draft == notesSource, "Undo did not restore both documents" );
            } ).ConfigureAwait( false );
    }
}
