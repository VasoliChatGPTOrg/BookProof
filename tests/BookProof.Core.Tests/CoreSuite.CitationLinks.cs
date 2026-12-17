using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    private const string UnmarkedCitationChapter = "kant.xhtml";
    private const string UnmarkedCitation = "(Kant, 1790)";

    [ Fact( DisplayName = "Linking selected citation text across inline markup records the exact visible range without changing the book, and Undo removes only the link" ) ]
    public async Task LinkSelectedText()
    {
        var ( session, buffer, source ) = CitationLinkSession( CitationChapter, await CitationBook() );
        var history = session.HistoryCount;
        var ( start, end ) = RangeOf( source, "(<em>", "2024)" );
        var records = session.Project.Citations.Items;
        var target = await session.LinkExistingCitationAsync( buffer, end, start, [ new( records[ 0 ].Key, "page", "12" ) ], ct: TestContext.Current.CancellationToken );
        var occurrence = session.Project.Citations.Occurrences.Single();
        Assert.True( target.NewId is null
            && occurrence.Ownership == CitationOwnership.LinkedExisting
            && occurrence.Anchor == new CitationAnchor( CitationChapter, "ref", CitationQuote, CitationLead.Length )
            && occurrence.Items.Single() == new CitationItem( records[ 0 ].Key, "page", "12" ),
            "The link did not record the visible citation text where it stands: " + occurrence.Anchor );
        Assert.True( session.Project.After!.GetDocumentSource( CitationChapter ) == source
            && session.HistoryCount == history + 1, "Linking changed the chapter or did not make one Undo step" );
        await session.LinkExistingCitationAsync( buffer, start, end, [ new( records[ 1 ].Key ) ], ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.Occurrences.Length == 2, "The same text could not also cite a second record" );
        var refused = false;
        try
        {
            await session.LinkExistingCitationAsync( buffer, start, end, [ new( records[ 0 ].Key ) ], ct: TestContext.Current.CancellationToken );
        }
        catch ( BookOperationRefusedException )
        {
            refused = true;
        }

        Assert.True( refused && session.Project.Citations.Occurrences.Length == 2, "The same records were linked to the same text twice" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.Occurrences.IsEmpty
            && session.Project.Citations.Items.Length == 2
            && session.Project.After!.GetDocumentSource( CitationChapter ) == source, "Undo did not remove exactly the links" );
    }

    [ Fact( DisplayName = "Linking text in a paragraph without an ID gives only that paragraph a new ID in the same Undo step and survives saving and export" ) ]
    public async Task LinkDraftText()
    {
        var book = await ChapterBook( ( UnmarkedCitationChapter, $"<p>Kant wrote {UnmarkedCitation} on judgment.</p><p id='bookproof-citation-1'>Taken</p>" ) );
        var ( session, buffer, source ) = CitationLinkSession( UnmarkedCitationChapter, book );
        var history = session.HistoryCount;
        var ( start, end ) = RangeOf( source, UnmarkedCitation, UnmarkedCitation );
        var target = await session.LinkExistingCitationAsync( buffer, start, end, [ new( session.Project.Citations.Items[ 0 ].Key ) ], ct: TestContext.Current.CancellationToken );
        var linked = session.Project.After!.GetDocumentSource( UnmarkedCitationChapter );
        Assert.True( target.NewId == "bookproof-citation-2"
            && linked == source.Replace( "<p>Kant", "<p id=\"bookproof-citation-2\">Kant", StringComparison.Ordinal )
            && session.HistoryCount == history + 1, "Only the paragraph should have received a new, unused ID in one step: " + linked );
        var resolved = CitationAnchors.Resolve( session.Project.After!, session.Project.Citations.Occurrences.Single().Anchor );
        Assert.True( resolved is { Status: CitationAnchorStatus.Resolved, Start: 11, Length: 12 }, "The new anchor does not resolve to the citation: " + resolved );
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await session.Project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var saved = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var exported = await Book.LoadBytesAsync( "linked.epub", await saved.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
            var ( restored, current ) = ( saved.Citations.Occurrences.Single(), session.Project.Citations.Occurrences.Single() );
            Assert.True( restored.Id == current.Id
                && restored.Anchor == current.Anchor
                && restored.Items.SequenceEqual( current.Items )
                && CitationAnchors.Resolve( exported, saved.Citations.Occurrences.Single().Anchor ).Status == CitationAnchorStatus.Resolved
                && exported.GetDocumentSource( UnmarkedCitationChapter ).Contains( UnmarkedCitation, StringComparison.Ordinal ),
                "The link did not survive saving or the exported EPUB lost the citation text" );
        }
        finally
        {
            File.Delete( path );
        }

        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( UnmarkedCitationChapter ) == source
            && session.Project.Citations.Occurrences.IsEmpty, "Undo did not restore the paragraph and the library together" );
    }

    [ Fact( DisplayName = "Linking refuses an empty or tag-splitting selection, a pending draft and a record outside the library without changing anything" ) ]
    public async Task InvalidLinks()
    {
        var ( session, buffer, source ) = CitationLinkSession( CitationChapter, await CitationBook() );
        var history = session.HistoryCount;
        var key = session.Project.Citations.Items[ 0 ].Key;
        var caret = source.IndexOf( "2024", StringComparison.Ordinal );
        var tag = source.IndexOf( "<em>", StringComparison.Ordinal ) + 2;
        foreach ( var ( anchor, active, items ) in new ( int, int, ImmutableArray<CitationItem> )[]
        {
            ( caret, caret, [ new( key ) ] ),
            ( tag, caret, [ new( key ) ] ),
            ( caret, caret + 4, [ new( key with
            {
                Item = "missing"
            } ) ] ),
            ( caret, caret + 4, [] )
        }

        )
        {
            var refused = false;
            try
            {
                await session.LinkExistingCitationAsync( buffer, anchor, active, items, ct: TestContext.Current.CancellationToken );
            }
            catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException )
            {
                refused = true;
            }

            Assert.True( refused, $"Linking {anchor}–{active} with {items.Length} records was not refused" );
        }

        session.UpdateDraft( buffer, source.Replace( "Title", "Edited title", StringComparison.Ordinal ) );
        var draftRefused = false;
        try
        {
            await session.LinkExistingCitationAsync( buffer, caret, caret + 4, [ new( key ) ], ct: TestContext.Current.CancellationToken );
        }
        catch ( BookOperationRefusedException )
        {
            draftRefused = true;
        }

        Assert.True( draftRefused
            && session.HistoryCount == history
            && session.Project.Citations.Occurrences.IsEmpty
            && session.Project.After!.GetDocumentSource( CitationChapter ) == source, "A refused link changed the library, the book or the history" );
    }
}
