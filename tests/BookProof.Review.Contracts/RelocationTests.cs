using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.Projection;

namespace Vipl.BookProof.Review.Contracts;

// #679 and #667: preserve CoreSuite.Citations, ReferenceCoordinates and ReviewDecisions cases that use EPUB path changes.
public sealed class RelocationTests : ComparisonFixtures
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
        foreach ( var replaceBaseline in new[] { false, true } )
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
}
