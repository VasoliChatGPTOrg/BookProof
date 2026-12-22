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

    // #467 ("notes/index/bibliography", "linked document locations"). The Index pane lists what updating the index would write, so the plan
    // names every marked place with the words of its paragraph, also a place that the index does not list yet.
    [ Fact( DisplayName = "The planned index names every marked place with the words around it and counts the marks it adds and the locators it removes" ) ]
    public async Task PlansIndexPlaces()
    {
        const string marks = "<p>One two three four five six seven eight nine the <span id='i1' epub:type='index-term'>judgement</span> of taste claims the assent of everyone, which no concept supplies.</p>"
            + "<h2><em><span id='i2' epub:type='index-term'>judgement</span></em></h2><p>(<span id='i3' epub:type='index-term'>taste</span>)</p>";
        const string index = "<section epub:type='index'><ul epub:type='index-entry-list'><li epub:type='index-entry'><span epub:type='index-term'>taste</span>"
            + " <a epub:type='index-locator' href='chapter.xhtml#i3'>1</a>, <a epub:type='index-locator' href='chapter.xhtml#gone'>2</a></li><li epub:type='index-entry'>See also: beauty</li></ul></section>";
        const string epub = " xmlns:epub='http://www.idpf.org/2007/ops'";
        var ( session, _, _, _, _ ) = await NotesSession( $"<div{epub}>{marks}</div>", $"<div{epub}>{index}</div>" );
        var plan = SourceIndex.Plan( session.Project.After!, TestContext.Current.CancellationToken );
        Assert.Equal( ( "notes.xhtml", 2, 1 ), ( plan.IndexPath, plan.AddedOccurrences, plan.RemovedLocators ) );
        Assert.Equal( [ "judgement", "See also: beauty", "taste" ], plan.Entries.Select( entry => entry.Term ) );
        Assert.Equal( [ new( "chapter.xhtml", "i1", "… three four five six seven eight nine the judgement of taste claims the assent of everyone, …" ), new( "chapter.xhtml", "i2", "judgement" ) ], plan.Entries[ 0 ].Places );
        Assert.Empty( plan.Entries[ 1 ].Places );
        Assert.Equal( new( "chapter.xhtml", "i3", "(taste)" ), Assert.Single( plan.Entries[ 2 ].Places ) );
    }
}
