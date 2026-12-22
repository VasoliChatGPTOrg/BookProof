using Vipl.BookProof.EpubNavigation;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #659. Structural edits must relocate coordinates across changes and undo.
    [ Fact( DisplayName = "Reference coordinates follow splits, renames, merged content and undo, and a replaced revision unplaces them" ) ]
    public async Task ReferenceStructuralEdits()
    {
        var session = new EditingSession( new()
        {
            After = await ReferenceBook()
        } );
        session.ChangeReferences( session.Project.References, ReferenceSystems() );
        var source = session.Project.After!.GetDocumentSource( GreekChapter );
        var bekkerAt = source.LastIndexOf( "<p", source.IndexOf( "b1094", StringComparison.Ordinal ), StringComparison.Ordinal );
        var split = await session.SplitDocumentAsync( GreekChapter, source, bekkerAt, "bekker.xhtml", ct: TestContext.Current.CancellationToken );
        CheckPlaces( GreekChapter, split, BibleChapter );
        CheckSaved( GreekChapter, split );
        var renamed = await session.RenameResourceAsync( GreekChapter, "plato.xhtml", ct: TestContext.Current.CancellationToken );
        CheckPlaces( renamed, split, BibleChapter );
        CheckSaved( renamed, split );
        var bekker = session.Open( BookSide.Revision, split );
        var bible = session.Open( BookSide.Revision, BibleChapter );
        var bekkerXml = XDocument.Parse( bekker.Draft );
        var bibleXml = XDocument.Parse( bible.Draft );
        var paragraph = bekkerXml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "b1094" );
        var body = paragraph.Parent!;
        paragraph.Remove();
        body.Add( new XElement( body.Name.Namespace + "p", "Moved" ) );
        bibleXml.Descendants( body.Name ).Single().Add( paragraph );
        session.UpdateDraft( bekker, bekkerXml.ToString() );
        session.UpdateDraft( bible, bibleXml.ToString() );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        CheckPlaces( renamed, BibleChapter, BibleChapter );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckPlaces( renamed, split, BibleChapter );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckPlaces( GreekChapter, split, BibleChapter );
        CheckSaved( GreekChapter, split );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckPlaces( GreekChapter, GreekChapter, BibleChapter );
        CheckSaved( GreekChapter, GreekChapter );
        var schemes = session.Project.References.Schemes;
        session.SetBook( BookSide.Revision, await ReferenceBook() );
        var detached = session.Project.References;
        Assert.True( detached.Schemes.SequenceEqual( schemes ) && detached.Coordinates.Length == ReferenceSystems().Coordinates.Length && detached.Resolve( session.Project.After! ).All( state => state.Status == ReferenceCoordinateStatus.Unplaced ),
            "A replaced revision kept the previous revision's places or dropped the labels" );
        return;
        // A rename or split records the new path in the anchors; a manual move is found by the anchor's unique ID until then.
        void CheckSaved( string plato, string aristotle )
        {
            var coordinates = session.Project.References.Coordinates;
            var stephanus = coordinates.Single( coordinate => coordinate.Scheme == Stephanus.Id );
            Assert.True( stephanus.Anchor!.Path == plato && stephanus.End!.Path == plato && coordinates.Single( coordinate => coordinate.Scheme == Bekker.Id ).Anchor!.Path == aristotle,
                $"The saved anchors do not name {plato} and {aristotle}" );
        }

        void CheckPlaces( string plato, string aristotle, string verse )
        {
            var states = session.Project.References.Resolve( session.Project.After! );
            Assert.True( states.Count( state => state.Status == ReferenceCoordinateStatus.Resolved ) == 8, "A coordinate stopped resolving" );
            var stephanus = states.Single( state => state.Coordinate.Scheme == Stephanus.Id );
            Assert.True( stephanus is { Start.Path: var start, End.Path: var end } && start == plato && end == plato && stephanus.End!.Start == PlatoEndOffset,
                $"Expected Stephanus 514a in {plato}, got {stephanus.Start} – {stephanus.End}" );
            Assert.True( states.Single( state => state.Coordinate.Scheme == Bekker.Id ).Start?.Path == aristotle, $"Expected Bekker 1094a1 in {aristotle}" );
            Assert.True( states.Single( state => state.Coordinate.Scheme == Bible.Id ).Start?.Path == verse );
        }
    }

    [ Fact( DisplayName = "Citation ranges follow revision splits, renames, merged content and undo" ) ]
    public async Task CitationStructuralEdits()
    {
        var session = new EditingSession( new()
        {
            After = await CitationBook()
        } );
        session.ChangeCitations( session.Project.Citations, CitedWorks() );
        var source = session.Project.After!.GetDocumentSource( CitationChapter );
        var split = await session.SplitDocumentAsync( CitationChapter, source, source.IndexOf( "<p ", StringComparison.Ordinal ), "part.xhtml", ct: TestContext.Current.CancellationToken );
        CheckRange( split );
        var renamed = await session.RenameResourceAsync( split, "renamed.xhtml", ct: TestContext.Current.CancellationToken );
        CheckRange( renamed );
        var moved = session.Open( BookSide.Revision, renamed );
        var appendix = session.Open( BookSide.Revision, "appendix.xhtml" );
        var movedXml = XDocument.Parse( moved.Draft );
        var appendixXml = XDocument.Parse( appendix.Draft );
        var citation = movedXml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "ref" );
        var chapterBody = citation.Parent!;
        citation.Remove();
        chapterBody.Add( new XElement( chapterBody.Name.Namespace + "p", "See appendix" ) );
        appendixXml.Descendants( chapterBody.Name ).Single().Add( citation );
        session.UpdateDraft( moved, movedXml.ToString() );
        session.UpdateDraft( appendix, appendixXml.ToString() );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        CheckRange( appendix.Path );
        foreach ( var path in new[] { renamed, split, CitationChapter }

        )
        {
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            CheckRange( path );
        }

        return;
        void CheckRange( string path )
        {
            var anchor = session.Project.Citations.Occurrences.Single().Anchor;
            var result = CitationAnchors.Resolve( session.Project.After!, anchor );
            Assert.True( result.Status == CitationAnchorStatus.Resolved && result.Path == path && result.ElementId == anchor.ElementId, $"Expected the citation in {path}, got {result}" );
            Assert.True( result.Start == CitationLead.Length && result.Length == CitationQuote.Length );
        }
    }

    private const string One = "one.xhtml";
    private const string Two = "two.xhtml";

    private static async Task<EditingSession> ChapterSession( string one, string two ) => new( new()
    {
        After = await ChapterBook( ( One, one ), ( Two, two ) )
    } );

    // #463: "Reorder/split/merge/rename/reparent through existing or individually tracked atomic operations; … Test move across chapters, … Undo".
    [ Fact( DisplayName = "Citations and reference coordinates go with merged chapters and moved blocks, take the new ID of a repeated element and return with Undo" ) ]
    public async Task PlacesGoWithMovedContent()
    {
        var session = await ChapterSession( "<p id='ref'>One cites (Kant).</p>\n<p id='end'>Nothing.</p>", "<p id='ref'>Two cites (Kant).</p>\n<p id='own'>Then (Hume) follows (Kant).</p>" );
        var works = CitedWorks();
        ImmutableArray<CitationAnchor> places = [ new( One, "ref", "(Kant)", 10 ), new( Two, "ref", "(Kant)", 10 ), new( Two, "own", "(Kant)", 20 ) ];
        session.ChangeCitations( session.Project.Citations,
            works with
            {
                Occurrences = [ .. places.Select( place => works.Occurrences.Single() with
    {
        Id = Guid.NewGuid(), Anchor = place
    } ) ]
            } );
        session.ChangeReferences( session.Project.References,
            ReferenceSystems() with
            {
                Coordinates = [ Coordinate( MeinerPages, Label( "7" ), Two, "ref", "cites", 4 ) with
    {
        End = new( Two, "own", "follows", 12 )
    } ]
            } );

        await session.MergeWithNextAsync( One, ct: TestContext.Current.CancellationToken );
        CheckAnchors( [ places[ 0 ], new( One, "ref-1", "(Kant)", 10 ), new( One, "own", "(Kant)", 20 ) ] );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckAnchors( places );

        var source = session.Project.After!.GetDocumentSource( Two );
        await session.MoveBlocksAsync( Two, source, OffsetOf( source, "Two cites" ), OffsetOf( source, "Two cites" ), - 1, ct: TestContext.Current.CancellationToken );
        CheckAnchors( [ places[ 0 ], new( One, "ref-1", "(Kant)", 10 ), places[ 2 ] ] );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckAnchors( places );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        CheckAnchors( [ places[ 0 ], new( One, "ref-1", "(Kant)", 10 ), places[ 2 ] ] );
        return;

        void CheckAnchors( ImmutableArray<CitationAnchor> expected )
        {
            var book = session.Project.After!;
            var anchors = session.Project.Citations.Occurrences.Select( occurrence => occurrence.Anchor ).ToList();
            Assert.Equal( expected, anchors );
            Assert.All( anchors, anchor => Assert.True( CitationAnchors.ResolvesAsSaved( book, anchor ), $"{anchor} does not resolve where it is saved" ) );
            var coordinate = session.Project.References.Coordinates.Single();
            Assert.Equal( ( expected[ 1 ].Path, expected[ 1 ].ElementId, 4 ), ( coordinate.Anchor!.Path, coordinate.Anchor.ElementId, coordinate.Anchor.Start ) );
            Assert.Equal( ( expected[ 2 ].Path, expected[ 2 ].ElementId, 12 ), ( coordinate.End!.Path, coordinate.End.ElementId, coordinate.End.Start ) );
        }
    }

    // #463 and #686 (a coordinate captured at the caret names the innermost element with an ID, often the section around the chapter).
    [ Fact( DisplayName = "A coordinate anchored to the section around a chapter follows its words to the other half of a split and into the next document" ) ]
    public async Task PlacesInASectionFollowTheirWords()
    {
        var session = await ChapterSession( "<section id='ch1'>\n<p>First words.</p>\n<p>Second words.</p>\n<p>Third words.</p>\n</section>", "<section id='ch2'>\n<p>Two.</p>\n</section>" );
        var words = session.Project.After!.FindDocument( One )!.Dom.QuerySelector( "#ch1" )!.TextContent;
        session.ChangeReferences( session.Project.References,
            ReferenceSystems() with
            {
                Coordinates = [ .. new[] { "First", "Second", "Third" }.Select( word => Coordinate( MeinerPages, Label( word ), One, "ch1", word + " words", OffsetOf( words, word ) ) ) ]
            } );
        var saved = Anchors();
        var source = session.Project.After!.GetDocumentSource( One );
        var second = OffsetOf( source, "<p>Second" );

        var created = await session.SplitDocumentAsync( One, source, second, "one-2.xhtml", ct: TestContext.Current.CancellationToken );
        CheckPlaces( ( One, "ch1" ), ( created, "ch1" ), ( created, "ch1" ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( saved, Anchors() );

        await session.MoveBlocksAsync( One, source, OffsetOf( source, "Third" ), OffsetOf( source, "Third" ), 1, ct: TestContext.Current.CancellationToken );
        CheckPlaces( ( One, "ch1" ), ( One, "ch1" ), ( Two, "ch2" ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( saved, Anchors() );
        return;

        CitationAnchor[] Anchors() => [ .. session.Project.References.Coordinates.Select( coordinate => coordinate.Anchor! ) ];

        void CheckPlaces( params ( string Path, string Id )[] expected )
        {
            var anchors = Anchors();
            Assert.Equal( expected, anchors.Select( anchor => ( anchor.Path, anchor.ElementId ) ) );
            Assert.All( anchors, anchor => Assert.True( CitationAnchors.ResolvesAsSaved( session.Project.After!, anchor ), $"{anchor} does not resolve where it is saved" ) );
        }
    }
}
