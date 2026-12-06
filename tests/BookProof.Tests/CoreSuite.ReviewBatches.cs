namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static async Task<( EditingSession Session, Comparison Comparison )> BatchFixture( long historyBytes = EditingSession.DefaultHistoryByteLimit )
    {
        var before = await ChapterBook( ( "a.xhtml", "<p>First old ending. Another old ending.</p>" ), ( "b.xhtml", "<p>Third old ending. Fourth old ending.</p>" ) ).ConfigureAwait( false );
        var after = await ChapterBook( ( "a.xhtml", "<p>First new ending. Another new ending.</p>" ), ( "b.xhtml", "<p>Third new ending. Fourth new ending.</p>" ) ).ConfigureAwait( false );
        var session = new EditingSession( new ReviewProject
        {
            Before = before,
            After = after
        }, historyByteLimit: historyBytes );
        var comparison = ComparisonEngine.Compare( before, after, session.Project.Options );
        return ( session, comparison );
    }

    private async Task ReviewBatches()
    {
        await Test( "A file batch includes only the visible hunks anchored in its explicit source file",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                Check( comparison.Changes.Count == 4, "The batch fixture did not have four independent hunks" );
                var file = new ComparedFile( BookSide.Revision, "a.xhtml" );
                var first = comparison.Changes.First( change => comparison.FileOf( change ) == file );
                var other = comparison.Changes.First( change => comparison.FileOf( change )?.Path == "b.xhtml" );
                var preview = session.PreviewAcceptBatch( comparison, [ first, other ], ReviewBatchScope.SelectedFile, file );
                Check( preview.Targets is [ { Change: var target } ] && target.Fingerprint == first.Fingerprint, "The file scope included a hidden or unrelated hunk" );
                Check( preview is { ExcludedChanges: 3, Files.Length: 1 }, "The scope counts did not expose excluded changes" );
                var book = session.Project.After;
                await session.AcceptBatchAsync( preview ).ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( [ first.Fingerprint ] ), "Acceptance widened the approved file scope" );
                Check( ReferenceEquals( book, session.Project.After ), "A decision batch replaced the book" );
            } ).ConfigureAwait( false );

        await Test( "A visible queue preview counts existing decisions and preserves decisions outside its targets",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var changes = comparison.Changes;
                session.MarkReviewed( changes[ 0 ], true );
                session.MarkReviewed( changes[ 3 ], true );
                var preview = session.PreviewAcceptBatch( comparison, [ changes[ 0 ], changes[ 2 ] ], ReviewBatchScope.VisibleQueue );
                Check( preview is { NewDecisions: 1, Files.Length: 2, ExcludedChanges: 2 }, "The preview did not describe the visible subset" );
                var result = await session.AcceptBatchAsync( preview ).ConfigureAwait( false );
                Check( result is { NewDecisions: 1, AlreadyReviewed: 1 }, "The result did not distinguish new and existing decisions" );
                Check( session.Project.Reviewed.SetEquals( [ changes[ 0 ].Fingerprint, changes[ 2 ].Fingerprint, changes[ 3 ].Fingerprint ] ), "Acceptance changed an excluded decision" );
                Check( session.HistoryCount == 1, "One batch created multiple transactions" );
            } ).ConfigureAwait( false );

        await Test( "One Undo and Redo restore only batch decisions and preserve later decisions and all book objects",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var original = session.Project.Before;
                var revision = session.Project.After;
                var source = revision!.GetDocumentSource( "a.xhtml" );
                var targets = comparison.Changes.Take( 2 ).ToArray();
                await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, targets, ReviewBatchScope.VisibleQueue ) ).ConfigureAwait( false );
                var later = comparison.Changes.Last();
                session.MarkReviewed( later, true );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.SetEquals( [ later.Fingerprint ] ), "Undo changed a later decision outside the batch" );
                Check( session is { CanUndo: false, CanRedo: true }, "The batch was not one history step" );
                await session.RedoAsync().ConfigureAwait( false );
                Check( targets.All( change => session.Project.Reviewed.Contains( change.Fingerprint ) ) && session.Project.Reviewed.Contains( later.Fingerprint ), "Redo did not restore only the batch decisions" );
                Check( ReferenceEquals( original, session.Project.Before ) && ReferenceEquals( revision, session.Project.After ), "Review-only history reloaded a book" );
                Check( revision.GetDocumentSource( "a.xhtml" ) == source, "Review-only history changed source text" );
            } ).ConfigureAwait( false );

        await Test( "Batch acceptance retains invalid source drafts and follows the shared committed Undo policy",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "a.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
                var draft = buffer.Draft;
                var revision = session.Project.After;
                var preview = session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue );
                await session.AcceptBatchAsync( preview ).ConfigureAwait( false );
                Check( buffer.Draft == draft && buffer.Error is not null, "Batch acceptance changed the invalid draft" );
                Check( ReferenceEquals( revision, session.Project.After ), "Batch acceptance applied a draft" );
                try
                {
                    await session.UndoAsync().ConfigureAwait( false );
                    Check( false, "Committed Undo bypassed the unresolved draft policy" );
                }
                catch ( InvalidOperationException )
                {
                }

                buffer.Discard();
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.Reviewed.Count == 0, "Undo did not restore the pre-batch decisions after the draft was resolved" );
            } ).ConfigureAwait( false );

        await Test( "A forged target or changed source-file identity rejects the whole batch without partial decisions",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var preview = session.PreviewAcceptBatch( comparison, comparison.Changes.Take( 2 ), ReviewBatchScope.VisibleQueue );
                foreach ( var invalid in new[]
                         {
                             preview.Targets[ 1 ] with
                             {
                                 Change = preview.Targets[ 1 ].Change with
                                 {
                                     Fingerprint = "missing"
                                 }
                             },
                             preview.Targets[ 1 ] with
                             {
                                 File = new( BookSide.Revision, "hidden.xhtml" )
                             }
                         } )
                {
                    try
                    {
                        await session.AcceptBatchAsync( preview with
                        {
                            Targets = [ preview.Targets[ 0 ], invalid ]
                        } ).ConfigureAwait( false );
                        Check( false, "An invalid scope was accepted" );
                    }
                    catch ( InvalidOperationException )
                    {
                    }

                    Check( session.Project.Reviewed.Count == 0 && !session.CanUndo, "Validation applied only the valid part of a batch" );
                }
            } ).ConfigureAwait( false );

        // Introduced by 5372c0d5 "Add scoped review batch previews and decision-only Undo" (no issue cited): a cancelled or
        // stale batch preview records no decision and no history. Issue #512 (TD-65): the pre-cancelled token source is
        // scoped to the calls that must observe it.
        await Test( "Cancelled and stale previews cannot record decisions or history",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture().ConfigureAwait( false );
                var preview = session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue );
                using ( var cancelled = new CancellationTokenSource() )
                {
                    await cancelled.CancelAsync().ConfigureAwait( false );
                    try
                    {
                        await session.AcceptBatchAsync( preview, cancelled.Token ).ConfigureAwait( false );
                        Check( false, "A cancelled batch completed" );
                    }
                    catch ( OperationCanceledException )
                    {
                    }
                }

                session.MarkReviewed( comparison.Changes.Last(), true );
                try
                {
                    await session.AcceptBatchAsync( preview ).ConfigureAwait( false );
                    Check( false, "A stale preview completed" );
                }
                catch ( InvalidOperationException )
                {
                }

                Check( session.Project.Reviewed.Count == 1 && !session.CanUndo, "A refused batch changed newer decisions or history" );
            } ).ConfigureAwait( false );

        await Test( "An already reviewed batch is a no-op and decision payloads consume the history byte budget",
            async () =>
            {
                var ( session, comparison ) = await BatchFixture( historyBytes: 1 ).ConfigureAwait( false );
                var first = comparison.Changes[ 0 ];
                await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, [ first ], ReviewBatchScope.VisibleQueue ) ).ConfigureAwait( false );
                var version = session.ChangeVersion;
                var count = session.HistoryCount;
                var result = await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, [ first ], ReviewBatchScope.VisibleQueue ) ).ConfigureAwait( false );
                Check( result.NewDecisions == 0 && session.ChangeVersion == version && session.HistoryCount == count, "An already reviewed batch created another transaction" );
                await session.AcceptBatchAsync( session.PreviewAcceptBatch( comparison, [ comparison.Changes[ 1 ] ], ReviewBatchScope.VisibleQueue ) ).ConfigureAwait( false );
                Check( session is { HistoryCount: 1, TrimmedHistoryCount: > 0 }, "Decision history ignored the retention budget" );
                var assets = session.Project.After!.Resources.Sum( pair => ( long ) pair.Value.Length );
                Check( session.HistoryBytes > assets, "Review-state payloads were absent from history accounting" );
            } ).ConfigureAwait( false );
    }
}
