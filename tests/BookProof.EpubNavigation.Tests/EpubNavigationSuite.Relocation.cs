using System.Xml.Linq;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #679 and #667: preserve CoreSuite.Citations, ReferenceCoordinates and ReviewDecisions cases that use EPUB path changes.
public sealed partial class EpubNavigationSuite
{
    [ Fact( DisplayName = "Renaming a Revision file preserves review identities without depending on resource names" ) ]
    public async Task KeepsReviewIdentity()
    {
        var ( session, comparison ) = await BatchFixture();
        var selected = comparison.Changes.First();
        session.MarkReviewed( selected, true );
        await session.RenameResourceAsync( "a.xhtml", "renamed.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "Renaming source discarded its unchanged text decision" );
        var fresh = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options, ct: TestContext.Current.CancellationToken );
        Assert.True( fresh.FileOf( fresh.Changes.Single( change => change.Fingerprint == selected.Fingerprint ) )?.Path == "renamed.xhtml", "The retained identity did not follow the renamed resource" );
    }

    [ Fact( DisplayName = "A transaction's draft checkpoint contains only decisions matching that intermediate content" ) ]
    public async Task RestrictsDraftCheckpoint()
    {
        var ( session, comparison ) = await BatchFixture();
        foreach ( var change in comparison.Changes )
        {
            session.MarkReviewed( change, true );
        }

        var retained = comparison.Changes.Where( change => comparison.FileOf( change )?.Path == "b.xhtml" ).Select( change => change.Fingerprint ).ToArray();
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "new", "drafted", StringComparison.Ordinal ) );
        await session.RenameResourceAsync( "b.xhtml", "renamed.xhtml", ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.SetEquals( retained ), "The structure transaction lost unrelated decisions" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.SetEquals( retained ) && session.Project.After!.Resources.ContainsKey( "b.xhtml" ), "The draft checkpoint reintroduced obsolete decisions" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Reviewed.Count == comparison.Changes.Count, "Undo of the preceding drafts did not restore their decisions" );
    }

    [ Fact( DisplayName = "History never resurrects decisions from another baseline or comparison scope" ) ]
    public async Task RejectsUnrelatedHistory()
    {
        foreach ( var replaceBaseline in new[] { false, true }

        )
        {
            var ( session, comparison ) = await BatchFixture();
            session.MarkReviewed( comparison.Changes.Last(), true );
            await session.RenameResourceAsync( "a.xhtml", "renamed.xhtml", ct: TestContext.Current.CancellationToken );
            if ( replaceBaseline )
            {
                session.SetBook( BookSide.Original, await ChapterBook( ( "different.xhtml", "<p>Another baseline</p>" ) ) );
            }
            else
            {
                session.ChangeComparisonOptions( session.Project.Options with
                {
                    Scope = TextScope.All
                } );
            }

            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( session.Project.Reviewed.Count == 0, "History resurrected decisions with another baseline or scope" );
            await session.RedoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( session.Project.Reviewed.Count == 0, "Redo resurrected decisions with another baseline or scope" );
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
}
