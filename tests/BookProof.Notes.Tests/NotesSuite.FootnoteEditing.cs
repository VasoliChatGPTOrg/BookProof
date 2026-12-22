using System.Xml.Linq;
using Vipl.BookProof.Core;
using Vipl.BookProof.SourceModel;
using Xunit;

namespace Vipl.BookProof.Notes.Tests;

// #650 and #667. Preserve the original CoreSuite.FootnoteEditing cases and assertions with their owner.
public sealed partial class NotesSuite
{
    // #678. Editing the note or adding its first body text preserves the return target.
    private static void AssertReturnLink( XDocument xml )
    {
        var link = ListElement( xml, "back" );
        Assert.Equal( "return", link.Value );
        Assert.Equal( "#ref", link.Attribute( "href" )?.Value );
    }

    private const string ExistingNote = "<p id='paragraph'>Text <a id='ref' epub:type='noteref' href='#note'>[<em id='label'>1</em>]</a> continues.</p>" + "<!-- exact boundary --><aside id='note' epub:type='footnote' class='author'><p id='note-text'>Old <em id='word'>word</em></p><a id='back' epub:type='backlink' href='#ref'>back</a></aside>";

    [ Fact( DisplayName = "Footnote creation keeps exact surrounding source and preceding drafts as separate Undo checkpoints and exports reciprocal links" ) ]
    public async Task CreatesFootnote()
    {
        var session = await NoteSession();
        var original = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken );
        session.SetBook( BookSide.Original, original );
        var originalBytes = SnapshotResources( original );
        var book = session.Project.After!;
        var baseline = SnapshotResources( book );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        session.UpdateDraft( buffer, source + "<!-- preceding draft -->" );
        var pending = buffer.Draft;
        var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        session.UpdateDraft( other, other.Draft + "<!-- unrelated draft -->" );
        var otherDraft = other.Draft;
        var caret = pending.IndexOf( "Alpha", StringComparison.Ordinal ) + 2;
        var result = await session.EditFootnoteAsync( buffer, caret, caret, new( "[1]", "Č & 😀" ), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        var reference = NoteElements( xml, "noteref" ).Single();
        var note = NoteElements( xml, "footnote" ).Single();
        var backlink = NoteElements( xml, "backlink" ).Single();
        Assert.True( reference.Attribute( "href" )?.Value == "#" + note.Attribute( "id" )!.Value );
        Assert.True( backlink.Attribute( "href" )?.Value == "#" + reference.Attribute( "id" )!.Value );
        Assert.True( reference.Attribute( "role" )?.Value == "doc-noteref" && note.Attribute( "role" )?.Value == "doc-footnote" );
        Assert.True( note.Elements().First().Value == "Č & 😀" && result.Text[ result.Anchor .. result.Active ] == "[1]" );
        Assert.True( result.Text.StartsWith( pending[ .. caret ], StringComparison.Ordinal ) && result.Text.EndsWith( "</body></html><!-- preceding draft -->", StringComparison.Ordinal ) );
        Assert.True( !session.HasDrafts && other.Draft == otherDraft && buffer.Draft == result.Text );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == pending && other.Draft == otherDraft );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == source && other.Draft == other.Baseline );
        var reloaded = await ReplayAndExportAsync( session, "notes.epub", TestContext.Current.CancellationToken );
        Assert.True( reloaded.GetDocumentSource( buffer.Path ) == result.Text && reloaded.GetDocumentSource( other.Path ) == otherDraft );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path && entry.Key != other.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
        Assert.True( originalBytes.All( entry => original.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }

    // caf1dd504 refuses a note inside a link. The place directly before the link is outside it (found with #646).
    [ Fact( DisplayName = "A note can stand directly before a link but not inside it" ) ]
    public async Task PlacesNoteBeforeLink()
    {
        const string link = "<a href='#beta'>link</a>";
        var session = await NoteSession( "<p>Alpha" + link + "</p><p id='beta'>Beta</p>" );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var before = source.IndexOf( link, StringComparison.Ordinal );
        var inside = source.IndexOf( "link", StringComparison.Ordinal );
        await Assert.ThrowsAsync<InvalidDataException>( () => Insert( inside ) );
        Assert.Equal( source, buffer.Draft );
        var result = await Insert( before );
        Assert.StartsWith( source[ .. before ] + "<a ", result.Text, StringComparison.Ordinal );
        Assert.Contains( ">1</a>" + link + "</p>", result.Text, StringComparison.Ordinal );
        return;

        Task<SourceStructureResult> Insert( int caret ) => session.EditFootnoteAsync( buffer, caret, caret, new( "1", "Note" ), ct: TestContext.Current.CancellationToken );
    }

    [ Fact( DisplayName = "Footnote IDs avoid collisions across all content resources and remain unique on repeated insertion" ) ]
    public async Task AvoidsIdCollisions()
    {
        var session = await NoteSession( "<p>Alpha</p><p>Beta</p>" );
        await session.Project.After!.ReplaceDocumentSourceAsync( "chapters/next.xhtml", XhtmlSource( "<p id='bookproof-note-1'>Other</p><p id='bookproof-ref-1'>Reserved</p>" ), ct: TestContext.Current.CancellationToken );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        foreach ( var text in new[] { "Alpha", "Beta" }

        )
        {
            var caret = buffer.Draft.IndexOf( text, StringComparison.Ordinal ) + 2;
            await session.EditFootnoteAsync( buffer, caret, caret, new( text, "Note" ), ct: TestContext.Current.CancellationToken );
        }

        var xml = XDocument.Parse( buffer.Draft );
        var ids = session.Project.After!.AllDocuments.SelectMany( document => XDocument.Parse( document.Serialize() ).Descendants().Attributes( "id" ).Select( attribute => attribute.Value ) ).ToArray();
        Assert.True( ids.Distinct( StringComparer.Ordinal ).Count() == ids.Length );
        Assert.True( NoteElements( xml, "footnote" ).Count() == 2 && NoteElements( xml, "noteref" ).Count() == 2 );
        Assert.True( NoteElements( xml, "noteref" ).All( element => element.Attribute( "href" )?.Value != "#bookproof-note-1" ) );
    }

    [ Fact( DisplayName = "Editing a note from its reference body or backlink preserves inline IDs author markup and directional selections" ) ]
    public async Task EditsFromEveryLink()
    {
        foreach ( var selected in new[] { "[", "Old", ">back<" }

        )
        {
            var session = await NoteSession( ExistingNote );
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            var start = source.IndexOf( selected, StringComparison.Ordinal ) + ( selected == ">back<" ? 1 : 0 );
            var description = SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, start + 1, start, ct: TestContext.Current.CancellationToken );
            Assert.True( description is { Existing: true, Label: "[1]", Text: "Old word", Backlink: "back", References: 1 } );
            var result = await session.EditFootnoteAsync( buffer, start + 1, start, new( "[2]", "New word", "return" ), ct: TestContext.Current.CancellationToken );
            var xml = XDocument.Parse( result.Text );
            Assert.True( ListElement( xml, "ref" ).Value == "[2]" && ListElement( xml, "label" ).Value == "2" );
            Assert.True( ListElement( xml, "note-text" ).Value == "New word" && ListElement( xml, "word" ).Value == "word" );
            AssertReturnLink( xml );
            Assert.True( ListElement( xml, "note" ).Attribute( "class" )?.Value == "author" && result.Anchor > result.Active );
            Assert.True( result.Text.Contains( "<!-- exact boundary -->", StringComparison.Ordinal ) );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.Equal( source, buffer.Draft );
            await session.RedoAsync( ct: TestContext.Current.CancellationToken );
            Assert.Equal( result.Text, buffer.Draft );
        }
    }

    [ Fact( DisplayName = "A backlink-only note gains body text without losing its existing link identity" ) ]
    public async Task AddsBodyText()
    {
        var session = await NoteSession( "<p><a id='ref' epub:type='noteref' href='#note'>1</a></p><aside id='note' epub:type='footnote'><a id='back' role='doc-backlink' href='#ref'>back</a></aside>" );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var caret = buffer.Draft.IndexOf( ">back<", StringComparison.Ordinal ) + 1;
        var result = await session.EditFootnoteAsync( buffer, caret, caret, new( "1", "New text", "return" ), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        AssertReturnLink( xml );
        Assert.True( ListElement( xml, "note" ).Value.Contains( "New text", StringComparison.Ordinal ) );
        Assert.Equal( "New text", SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, result.Anchor, result.Active, ct: TestContext.Current.CancellationToken ).Text );
    }

    [ Fact( DisplayName = "Shared cross-resource notes repair every reciprocal backlink and missing reference ID in one atomic edit" ) ]
    public async Task RepairsBacklinks()
    {
        var session = await NoteSession( "<p>Text <a epub:type='noteref' href='chapters/next.xhtml#note'>1</a></p>" );
        await session.Project.After!.ReplaceDocumentSourceAsync( "chapters/next.xhtml", NoteSource( "<p><a id='second-ref' role='doc-noteref' href='#note'>2</a></p><aside id='note' role='doc-endnote'><p id='body-text'>Old</p></aside>" ), ct: TestContext.Current.CancellationToken );
        var ( buffer, other ) = OpenSourceBuffers( session );
        var before = buffer.Draft;
        var otherBefore = other.Draft;
        var caret = before.IndexOf( ">1<", StringComparison.Ordinal ) + 1;
        var captured = FootnoteCatalog.Capture( session );
        var target = SourceFootnotes.Describe( captured, buffer.Path, caret, caret, ct: TestContext.Current.CancellationToken );
        Assert.True( target is { Existing: true, NotePath: "chapters/next.xhtml", References: 2 } );
        var result = await session.EditFootnoteAsync( buffer, caret, caret, new( "[1]", "Shared note", "return" ), ct: TestContext.Current.CancellationToken );
        var reference = NoteElements( XDocument.Parse( result.Text ), "noteref" ).Single();
        var xml = XDocument.Parse( other.Draft );
        var links = NoteElements( xml, "backlink" ).ToArray();
        Assert.True( reference.Attribute( "id" ) is not null && ListElement( xml, "second-ref" ).Value == "2" );
        Assert.True( links.Length == 2 && links.All( element => element.Value == "return" ) );
        Assert.Contains( links, element => element.Attribute( "href" )?.Value == "../book.xhtml#" + reference.Attribute( "id" )!.Value );
        Assert.Contains( links, element => element.Attribute( "href" )?.Value == "#second-ref" );
        Assert.Equal( "Shared note", ListElement( xml, "body-text" ).Value );
        Assert.True( SourceFootnotes.Describe( captured, buffer.Path, caret, caret, ct: TestContext.Current.CancellationToken ).Text == "Old", "A captured note catalog changed with the live book" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == before && other.Draft == otherBefore );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( 2, NoteElements( XDocument.Parse( other.Draft ), "backlink" ).Count() );
    }

    // Introduced by caf1dd50 "Implement reciprocal footnote editing across XHTML resources" (no issue cited): invalid
    // drafts, incompatible selections, restrictive profiles and cancellation leave footnote resources and history
    // untouched.
    [ Fact( DisplayName = "Invalid drafts incompatible selections profiles and cancellation leave footnote resources and history untouched" ) ]
    public async Task RefusesInvalidEdits()
    {
        foreach ( var refusal in new[]
        {
            "invalid",
            "profile",
            "selection",
            "cancel",
            "empty"
        }

        )
        {
            var ( session, book, baseline ) = await SourceWithBaselineAsync();
            var ( buffer, other ) = OpenSourceBuffers( session );
            var caret = buffer.Draft.IndexOf( "Alpha", StringComparison.Ordinal );
            switch ( refusal )
            {
                case "invalid":
                    session.UpdateDraft( other, "<html" );
                    break;
                case "profile":
                    session.ChangeValidationProfile( session.Project.Profile with
                    {
                        AllowedAttributes = ValidationProfile.Set( [] )
                    } );
                    break;
            }

            var history = session.HistoryCount;
            var rejected = false;
            using var cancellation = new CancellationTokenSource();
            if ( refusal == "cancel" )
            {
                await cancellation.CancelAsync();
            }

            try
            {
                await session.EditFootnoteAsync( buffer, caret, refusal == "selection" ? caret + 2 : caret, new( "1", refusal == "empty" ? "" : "Note" ), cancellation.Token );
            }
            catch ( Exception error ) when ( error is InvalidDataException or BookOperationRefusedException or OperationCanceledException )
            {
                rejected = true;
            }

            Assert.True( rejected && session.HistoryCount == history && ReferenceEquals( book, session.Project.After ), refusal );
            Assert.True( baseline.All( entry => book.Resources[ entry.Key ] == entry.Value ) );
            Assert.True( buffer.Draft == buffer.Baseline && ( refusal != "invalid" || other.Draft == "<html" ) );
        }
    }

    [ Fact( DisplayName = "Broken duplicate remote orphan and nested note targets are refused without changing source" ) ]
    public async Task RejectsBrokenTargets()
    {
        foreach ( var markup in new[]
        {
            "<p><a epub:type='noteref' href='#missing'>1</a></p>",
            "<p><a epub:type='noteref' href='#note'>1</a></p><aside id='note' role='doc-footnote'>A</aside><aside id='note' role='doc-footnote'>B</aside>",
            "<p><a epub:type='noteref' href='https://example.org/#note'>1</a></p>",
            "<aside id='note' role='doc-footnote'>1</aside>",
            "<p><a epub:type='noteref' href='#note'>1</a><a id='note' role='doc-footnote'>Body</a></p>"
        }

        )
        {
            var session = await NoteSession( markup );
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            var before = buffer.Draft;
            var caret = before.IndexOf( ">1<", StringComparison.Ordinal ) + 1;
            SourceRejected( () => SourceFootnotes.Describe( FootnoteCatalog.Capture( session ), buffer.Path, caret, caret, ct: TestContext.Current.CancellationToken ) );
            Assert.True( buffer.Draft == before && session.HistoryCount == 0 );
        }
    }

    private static IEnumerable<XElement> NoteElements( XDocument document, string type ) => document.Descendants().Where( element => ( string? ) element.Attribute( XName.Get( "type", NoteNamespace ) ) == type );
}
