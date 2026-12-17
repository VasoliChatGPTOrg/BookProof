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
        var ( session, comparison, _, retained ) = await ReviewedDraftAsync( "drafted" );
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
}
