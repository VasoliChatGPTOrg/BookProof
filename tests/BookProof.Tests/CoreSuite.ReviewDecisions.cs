namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ReviewDecisions()
    {
        await Test( "A correction invalidates only its content identity and retains repeated unchanged hunks across shifted Revision offsets",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var original = session.Project.Before!;
                var originalBytes = original.OriginalContent;
                var selected = comparison.Changes.First();
                var expected = comparison.Changes.Skip( 1 ).Select( change => change.Fingerprint ).ToArray();
                await session.ReviewChangeAsync( comparison, selected, ChangeReviewAction.ApplyCorrection, "substantially revised" ).ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( expected ), "Correction lost unchanged decisions or kept the changed occurrence" );
                var fresh = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options );
                Check( fresh.Changes.Last().AfterStart != comparison.Changes.Last().AfterStart, "The test did not shift later Revision offsets" );
                Check( fresh.Changes.Where( change => expected.Contains( change.Fingerprint ) ).Count() == expected.Length, "An unchanged occurrence lost its stable fingerprint" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( comparison.Changes.Select( change => change.Fingerprint ) ), "Undo did not restore decisions for the restored text" );
                await session.RedoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( expected ), "Redo restored a decision for superseded content" );
                Check( original.OriginalContent.SequenceEqual( originalBytes ), "Decision retention changed Original bytes" );
            } ).ConfigureAwait( false );

        await Test( "Applying drafts invalidates changed hunks while retaining decisions in an untouched file",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var retained = comparison.Changes.Where( change => comparison.FileOf( change )?.Path == "b.xhtml" ).Select( change => change.Fingerprint ).ToArray();
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "new", "corrected", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( !buffer.Modified && session.Project.Reviewed.SetEquals( retained ), "Apply cleared an unrelated file or retained obsolete decisions" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.Count == comparison.Changes.Count, "Undo of Apply lost the preceding review state" );
            } ).ConfigureAwait( false );

        await Test( "Renaming a Revision file preserves review identities without depending on resource names",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var selected = comparison.Changes.First();
                session.MarkReviewed( selected, true );
                await session.RenameResourceAsync( "a.xhtml", "renamed.xhtml" ).ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "Renaming source discarded its unchanged text decision" );
                var fresh = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options );
                Check( fresh.FileOf( fresh.Changes.Single( change => change.Fingerprint == selected.Fingerprint ) )?.Path == "renamed.xhtml", "The retained identity did not follow the renamed resource" );
            } ).ConfigureAwait( false );

        await Test( "A transaction's draft checkpoint contains only decisions matching that intermediate content",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var retained = comparison.Changes.Where( change => comparison.FileOf( change )?.Path == "b.xhtml" ).Select( change => change.Fingerprint ).ToArray();
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "new", "drafted", StringComparison.Ordinal ) );
                await session.RenameResourceAsync( "b.xhtml", "renamed.xhtml" ).ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( retained ), "The structure transaction lost unrelated decisions" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( retained ) && session.Project.After!.Resources.ContainsKey( "b.xhtml" ), "The draft checkpoint reintroduced obsolete decisions" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.Count == comparison.Changes.Count, "Undo of the preceding drafts did not restore their decisions" );
            } ).ConfigureAwait( false );

        await Test( "Only current committed analysis can prune external content changes and pruning marks the project unsaved once",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                foreach ( var change in comparison.Changes )
                {
                    session.MarkReviewed( change, true );
                }

                var analysis = new ReviewAnalysis();
                await analysis.PrepareAsync( session.Project, session.ChangeVersion ).ConfigureAwait( false );
                session.Project.After!.FindDocument( "a.xhtml" )!.Edit( dom => dom.Body!.TextContent = "Completely changed content" );
                session.MarkSaved();
                Check( !analysis.ReconcileReviewDecisions( session ) && session.Project.Reviewed.Count == comparison.Changes.Count, "Stale analysis pruned current decisions" );
                await analysis.PrepareAsync( session.Project, session.ChangeVersion ).ConfigureAwait( false );
                var version = session.ChangeVersion;
                Check( analysis.ReconcileReviewDecisions( session ), "Current analysis retained obsolete content decisions" );
                Check( session.Project.Reviewed.Count == 2 && session.Dirty && session.ChangeVersion == version + 1, "Pruning did not retain the untouched file and record one project mutation" );
                Check( !analysis.ReconcileReviewDecisions( session ) && session.ChangeVersion == version + 1, "Unchanged analysis repeatedly dirtied the project" );
            } ).ConfigureAwait( false );

        await Test( "History never resurrects decisions from another baseline or comparison scope",
            async () =>
            {
                foreach ( var replaceBaseline in new[] { false, true } )
                {
                    var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                    session.MarkReviewed( comparison.Changes.Last(), true );
                    await session.RenameResourceAsync( "a.xhtml", "renamed.xhtml" ).ConfigureAwait( false );
                    if ( replaceBaseline )
                    {
                        session.SetBook( BookSide.Original, await ChapterBook( ( "different.xhtml", "<p>Another baseline</p>" ) ).ConfigureAwait( false ) );
                    }
                    else
                    {
                        session.ChangeComparisonOptions( session.Project.Options with
                        {
                            Scope = TextScope.All
                        } );
                    }

                    await session.UndoAsync().ConfigureAwait( false );
                    Check( session.Project.Reviewed.Count == 0, "History resurrected decisions with another baseline or scope" );
                    await session.RedoAsync().ConfigureAwait( false );
                    Check( session.Project.Reviewed.Count == 0, "Redo resurrected decisions with another baseline or scope" );
                }
            } ).ConfigureAwait( false );

        await Test( "Decision-only Redo validates old flags against the current baseline without replacing either live book",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue ) ).ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                var original = await ChapterBook( ( "different.xhtml", "<p>Another baseline</p>" ) ).ConfigureAwait( false );
                session.SetBook( BookSide.Original, original );
                var revision = session.Project.After;
                await session.RedoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.Count == 0, "Decision-only Redo accepted obsolete identities" );
                Check( ReferenceEquals( original, session.Project.Before ) && ReferenceEquals( revision, session.Project.After ), "Decision-only Redo replaced a live book" );
            } ).ConfigureAwait( false );

        await Test( "A saved project keeps matching decisions and removes unknown identities only after current analysis",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var selected = comparison.Changes.Last();
                var project = new ReviewProject
                {
                    Before = session.Project.Before,
                    After = session.Project.After,
                    Reviewed = [ selected.Fingerprint, "obsolete identity" ]
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = new EditingSession( await ReviewProject.LoadAsync( path ).ConfigureAwait( false ) );
                    Check( loaded.Project.Reviewed.Count == 2, "Loading silently rewrote persisted review state" );
                    var analysis = new ReviewAnalysis();
                    await analysis.PrepareAsync( loaded.Project, loaded.ChangeVersion ).ConfigureAwait( false );
                    Check( analysis.ReconcileReviewDecisions( loaded ) && loaded.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "Current analysis did not retain the saved matching identity" );
                    await loaded.Project.SaveAsync( path ).ConfigureAwait( false );
                    Check( ( await ReviewProject.LoadAsync( path ).ConfigureAwait( false ) ).Reviewed.SetEquals( [ selected.Fingerprint ] ), "The reconciled decision did not survive another round trip" );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
    }
}
