namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ReviewDecisions()
    {
        await Test( "A correction invalidates only its content identity and retains repeated unchanged hunks across shifted Revision offsets",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture();
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var original = session.Project.Before!;
                var originalBytes = original.OriginalContent;
                var selected = comparison.Changes.First();
                var expected = comparison.Changes.Skip( 1 ).Select( change => change.Fingerprint ).ToArray();
                await session.ReviewChangeAsync( comparison, selected, ChangeReviewAction.ApplyCorrection, "substantially revised" );
                Check( session.Project.Reviewed.SetEquals( expected ), "Correction lost unchanged decisions or kept the changed occurrence" );
                var fresh = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options );
                Check( fresh.Changes.Last().AfterStart != comparison.Changes.Last().AfterStart, "The test did not shift later Revision offsets" );
                Check( fresh.Changes.Count( change => expected.Contains( change.Fingerprint ) ) == expected.Length, "An unchanged occurrence lost its stable fingerprint" );
                await session.UndoAsync();
                Check( session.Project.Reviewed.SetEquals( comparison.Changes.Select( change => change.Fingerprint ) ), "Undo did not restore decisions for the restored text" );
                await session.RedoAsync();
                Check( session.Project.Reviewed.SetEquals( expected ), "Redo restored a decision for superseded content" );
                Check( original.OriginalContent.SequenceEqual( originalBytes ), "Decision retention changed Original bytes" );
            } );

        await Test( "Applying drafts invalidates changed hunks while retaining decisions in an untouched file",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture();
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var retained = comparison.Changes.Where( change => comparison.FileOf( change )?.Path == "b.xhtml" ).Select( change => change.Fingerprint ).ToArray();
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "new", "corrected", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync();
                Check( !buffer.Modified && session.Project.Reviewed.SetEquals( retained ), "Apply cleared an unrelated file or retained obsolete decisions" );
                await session.UndoAsync();
                // afe3b707. Undo must restore the original identities, including decisions invalidated by Apply.
                Check( session.Project.Reviewed.SetEquals( comparison.Changes.Select( change => change.Fingerprint ) ) );
                Check( session.Project.Reviewed.Count == comparison.Changes.Count, "Undo of Apply lost the preceding review state" );
            } );

        await Test( "Decision-only Redo validates old flags against the current baseline without replacing either live book",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture();
                await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue ) );
                await session.UndoAsync();
                var original = await ChapterBook( ( "different.xhtml", "<p>Another baseline</p>" ) );
                session.SetBook( BookSide.Original, original );
                var revision = session.Project.After;
                await session.RedoAsync();
                Check( session.Project.Reviewed.Count == 0, "Decision-only Redo accepted obsolete identities" );
                Check( ReferenceEquals( original, session.Project.Before ) && ReferenceEquals( revision, session.Project.After ), "Decision-only Redo replaced a live book" );
            } );
    }
}
