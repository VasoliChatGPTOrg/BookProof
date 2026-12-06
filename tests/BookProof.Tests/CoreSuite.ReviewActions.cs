using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static async Task<( EditingSession Session, Comparison Comparison )> ReviewFixture()
    {
        var ( before, after ) = await ChapterPair( "<p>Alpha baseline omega</p>", "<p>Alpha revised omega</p>" ).ConfigureAwait( false );
        var session = ReviewSession( before, after, new() );
        return ( session, ComparisonEngine.Compare( before, after, session.Project.Options ) );
    }

    private static EditingSession ReviewSession( Book before, Book after, CompareOptions options ) => new( new ReviewProject
    {
        Before = before,
        After = after,
        Options = options
    } );

    private async Task ReviewActions()
    {
        await Test( "Accept Revision records an idempotent decision without applying drafts or changing either book",
            async () =>
            {
                var ( session, comparison ) = await ReviewFixture().ConfigureAwait( false );
                var original = session.Project.Before!;
                var revision = session.Project.After!;
                var originalSource = original.GetDocumentSource( "chapter.xhtml" );
                var revisionSource = revision.GetDocumentSource( "chapter.xhtml" );
                var buffer = session.Open( BookSide.Revision, "chapter.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
                var draft = buffer.Draft;
                var change = comparison.Changes.Single();
                var result = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.AcceptRevision, "unapplied correction" ).ConfigureAwait( false );
                Check( result is { ContentChanged: false, DecisionChanged: true }, "Accept did not record a review-only decision" );
                Check( session.Project.Reviewed.Contains( change.Fingerprint ), "Accept did not retain the selected decision" );
                Check( ReferenceEquals( revision, session.Project.After ) && revision.GetDocumentSource( "chapter.xhtml" ) == revisionSource, "Accept replaced Revision content" );
                Check( original.GetDocumentSource( "chapter.xhtml" ) == originalSource, "Accept changed Original content" );
                Check( buffer.Draft == draft && buffer.Error is not null, "Accept applied or discarded the invalid draft" );
                var version = session.ChangeVersion;
                var again = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.AcceptRevision ).ConfigureAwait( false );
                Check( !again.DecisionChanged && session.ChangeVersion == version, "Accepting an existing decision created another mutation" );
                Check( !session.CanUndo, "A review-only decision created a content transaction" );
            } ).ConfigureAwait( false );

        await Test( "Restore Original takes the validated baseline hunk ignores correction text and undoes atomically",
            async () =>
            {
                var ( session, comparison ) = await ReviewFixture().ConfigureAwait( false );
                var revisionSource = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
                var original = session.Project.Before!;
                var originalBytes = original.OriginalContent;
                var assets = session.Project.After.Resources.Where( pair => pair.Key != "chapter.xhtml" ).ToArray();
                var result = await session.ReviewChangeAsync( comparison, comparison.Changes.Single(), ChangeReviewAction.RestoreOriginal, "wrong correction" ).ConfigureAwait( false );
                Check( result is { ContentChanged: true, DecisionChanged: false }, "Restore did not create exactly a content edit" );
                Check( TextProjection.Build( session.Project.After!, session.Project.Options ).Text == comparison.Before.Text, "Restore did not use the exact baseline hunk text" );
                Check( assets.All( pair => session.Project.After!.Resources[ pair.Key ].SequenceEqual( pair.Value ) ), "Restore changed unrelated package resources" );
                Check( original.OriginalContent.SequenceEqual( originalBytes ), "Restore changed Original bytes" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "chapter.xhtml" ) == revisionSource, "One Undo did not restore the preceding Revision source" );
                Check( !session.CanUndo, "One Restore created multiple transactions" );
            } ).ConfigureAwait( false );

        await Test( "An unchanged correction creates no transaction while a changed correction preserves surrounding text",
            async () =>
            {
                var ( session, comparison ) = await ReviewFixture().ConfigureAwait( false );
                var change = comparison.Changes.Single();
                var revision = session.Project.After;
                var version = session.ChangeVersion;
                var unchanged = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, change.AfterText ).ConfigureAwait( false );
                Check( unchanged is { ContentChanged: false, DecisionChanged: false }, "An unchanged correction reported a mutation" );
                Check( ReferenceEquals( revision, session.Project.After ) && session.ChangeVersion == version && !session.CanUndo, "An unchanged correction replaced source or history" );
                await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, "corrected" ).ConfigureAwait( false );
                var text = TextProjection.Build( session.Project.After!, session.Project.Options ).Text;
                Check( text == comparison.After.Text.Replace( change.AfterText, "corrected", StringComparison.Ordinal ), "Correction changed text outside the hunk" );
                Check( session is { CanUndo: true, Project.Reviewed.Count: 0 }, "Applying a correction silently accepted the remaining difference" );
            } ).ConfigureAwait( false );

        await Test( "Stale or forged review requests cannot change the current book decisions or Undo history",
            async () =>
            {
                var ( session, comparison ) = await ReviewFixture().ConfigureAwait( false );
                var change = comparison.Changes.Single();
                foreach ( var action in Enum.GetValues<ChangeReviewAction>() )
                {
                    var refused = false;
                    try
                    {
                        await session.ReviewChangeAsync( comparison, change with
                        {
                            BeforeText = "forged"
                        }, action, "replacement" ).ConfigureAwait( false );
                    }
                    catch ( InvalidOperationException )
                    {
                        refused = true;
                    }

                    Check( refused && !session.CanUndo && session.Project.Reviewed.Count == 0, "A forged request mutated review state" );
                }

                var book = session.Project.After!;
                book.Documents.Single().Edit( dom => dom.Body!.TextContent = "Newer content" );
                var current = book.GetDocumentSource( "chapter.xhtml" );
                try
                {
                    await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.RestoreOriginal ).ConfigureAwait( false );
                    Check( false, "An obsolete hunk was restored" );
                }
                catch ( InvalidOperationException )
                {
                }

                Check( book.GetDocumentSource( "chapter.xhtml" ) == current && !session.CanUndo, "A stale hunk replaced the newer book" );
            } ).ConfigureAwait( false );

        // Issue #38 (REVIEW-12): corrections, source drafts and Undo follow one pending draft policy; a cancelled review
        // action or an invalid draft changes no content and leaves no partial history. Issue #512 (TD-65): the
        // pre-cancelled token source is scoped to the calls that must observe it.
        await Test( "Cancelled review actions and invalid drafts refuse content changes without partial history",
            async () =>
            {
                var ( session, comparison ) = await ReviewFixture().ConfigureAwait( false );
                var revision = session.Project.After;
                using ( var cancellation = new CancellationTokenSource() )
                {
                    await cancellation.CancelAsync().ConfigureAwait( false );
                    foreach ( var action in Enum.GetValues<ChangeReviewAction>() )
                    {
                        try
                        {
                            await session.ReviewChangeAsync( comparison, comparison.Changes.Single(), action, "replacement", cancellation.Token ).ConfigureAwait( false );
                            Check( false, "A cancelled review action completed" );
                        }
                        catch ( OperationCanceledException )
                        {
                        }
                    }
                }

                var buffer = session.Open( BookSide.Revision, "chapter.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
                var draft = buffer.Draft;
                try
                {
                    await session.ReviewChangeAsync( comparison, comparison.Changes.Single(), ChangeReviewAction.RestoreOriginal ).ConfigureAwait( false );
                    Check( false, "Restore accepted an invalid source draft" );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, "chapter.xhtml" ), "The refusal did not name the invalid draft: " + error.Message );
                }

                Check( ReferenceEquals( revision, session.Project.After ) && session is { CanUndo: false, Project.Reviewed.Count: 0 }, "A refused action changed committed state" );
                Check( buffer.Draft == draft, "A refused action changed the draft" );
            } ).ConfigureAwait( false );
    }

    private async Task DraftPolicyChecks()
    {
        await Test( "A correction commits valid pending drafts with it in one step after them, refuses a hunk the drafts changed, and Undo waits for drafts naming their files",
            async () =>
            {
                var ( session, comparison ) = await ReviewFixture().ConfigureAwait( false );
                var change = comparison.Changes.Single();
                var revisionSource = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
                var buffer = ReplaceRevisionDraftText( session, "chapter.xhtml", "omega</p>", "omega</p><p>Draft paragraph</p>" );
                Check( session.DescribeHistory( null, false ).Scope == HistoryScope.PendingDrafts
                       && DraftPolicy.HistoryBlocked( session.Buffers ) == ErrorText.Format( ErrorText.ApplyOrDiscardTheDraftsOfBeforeUndoRedo, "chapter.xhtml" ),
                    "Pending drafts did not hold Undo with the files named" );

                var result = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, "corrected" ).ConfigureAwait( false );
                var written = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
                Check( result.ContentChanged && !buffer.Modified && written.Contains( "Alpha corrected omega", StringComparison.Ordinal ) && written.Contains( "Draft paragraph", StringComparison.Ordinal ),
                    "The correction did not commit the valid draft with it: " + written );
                await session.UndoAsync().ConfigureAwait( false );
                var undone = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
                Check( undone.Contains( "Alpha revised omega", StringComparison.Ordinal ) && undone.Contains( "Draft paragraph", StringComparison.Ordinal ), "The first Undo did not keep the committed draft: " + undone );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "chapter.xhtml" ) == revisionSource, "The second Undo did not restore the source before the draft" );

                buffer = session.Open( BookSide.Revision, "chapter.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "revised", "rewritten", StringComparison.Ordinal ) );
                var pending = buffer.Draft;
                try
                {
                    await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.RestoreOriginal ).ConfigureAwait( false );
                    Check( false, "A hunk the draft changed was restored" );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == ErrorText.ThisChangeIsStaleCompareAgain, "The changed hunk was not refused as stale: " + error.Message );
                }
                Check( buffer.Draft == pending && buffer.Modified && session.Project.After!.GetDocumentSource( "chapter.xhtml" ) == revisionSource && session.CanRedo,
                    "A refused correction committed the draft or changed history" );
            } ).ConfigureAwait( false );
    }
}
