using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.ReviewEngine.Localization;
using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    private static async Task<( EditingSession Session, Comparison Comparison )> ReviewFixture()
    {
        var ( before, after ) = await ChapterPair( "<p>Alpha baseline omega</p>", "<p>Alpha revised omega</p>" );
        var session = ReviewSession( before, after, new() );
        return ( session, ComparisonEngine.Compare( before, after, session.Project.Options, ct: TestContext.Current.CancellationToken ) );
    }

    [ Fact( DisplayName = "Accept Revision records an idempotent decision without applying drafts or changing either book" ) ]
    public async Task AcceptRevision()
    {
        var ( session, comparison ) = await ReviewFixture();
        var original = session.Project.Before!;
        var revision = session.Project.After!;
        var originalSource = original.GetDocumentSource( "chapter.xhtml" );
        var revisionSource = revision.GetDocumentSource( "chapter.xhtml" );
        var buffer = session.Open( BookSide.Revision, "chapter.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
        var draft = buffer.Draft;
        var change = comparison.Changes.Single();
        var result = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.AcceptRevision, "unapplied correction", ct: TestContext.Current.CancellationToken );
        Assert.True( result is { ContentChanged: false, DecisionChanged: true }, "Accept did not record a review-only decision" );
        Assert.True( session.Project.Reviewed.Contains( change.Fingerprint ), "Accept did not retain the selected decision" );
        Assert.True( ReferenceEquals( revision, session.Project.After )
            && revision.GetDocumentSource( "chapter.xhtml" ) == revisionSource, "Accept replaced Revision content" );
        Assert.True( original.GetDocumentSource( "chapter.xhtml" ) == originalSource, "Accept changed Original content" );
        Assert.True( buffer.Draft == draft && buffer.Error is not null, "Accept applied or discarded the invalid draft" );
        var version = session.ChangeVersion;
        var again = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.AcceptRevision, ct: TestContext.Current.CancellationToken );
        Assert.True( !again.DecisionChanged && session.ChangeVersion == version, "Accepting an existing decision created another mutation" );
        Assert.False( session.CanUndo, "A review-only decision created a content transaction" );
    }

    // #739: the change list compares the valid text of the drafts after a typing pause. Without the drafts, Accept refused such a change as stale.
    [ Fact( DisplayName = "Accept records a change that only a valid draft has and keeps it until the draft is gone" ) ]
    public async Task AcceptDraftedRevision()
    {
        var ( session, committed ) = await ReviewFixture();
        using var analysis = new ReviewAnalysis( _ => [] );
        await analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: TestContext.Current.CancellationToken );
        var buffer = session.Open( BookSide.Revision, "chapter.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "revised", "drafted", StringComparison.Ordinal ) );
        var drafts = await analysis.PreviewDraftsAsync( session, TestContext.Current.CancellationToken );
        Assert.Same( analysis.Comparison, drafts!.Committed );
        var change = Assert.Single( drafts.Comparison!.Changes );

        var result = await session.ReviewChangeAsync( drafts.Comparison, change, ChangeReviewAction.AcceptRevision, ct: TestContext.Current.CancellationToken );
        Assert.True( result is { ContentChanged: false, DecisionChanged: true } && buffer is { Modified: true } && !session.CanUndo );
        Assert.False( analysis.ReconcileReviewDecisions( session ), "The decision about the draft was dropped while the draft waits" );
        Assert.Contains( change.Fingerprint, session.Project.Reviewed );

        // The change of the committed books is no longer there once a draft replaced its words.
        var stale = await Assert.ThrowsAnyAsync<InvalidOperationException>( () =>
            session.ReviewChangeAsync( committed, committed.Changes.Single(), ChangeReviewAction.AcceptRevision, ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( ReviewEngineErrors.ThisChangeIsStaleCompareAgain, stale.Message );

        session.UpdateDraft( buffer, buffer.Draft.Replace( "drafted", "revised", StringComparison.Ordinal ) );
        Assert.False( buffer.Modified );
        Assert.True( analysis.ReconcileReviewDecisions( session ) );
        Assert.DoesNotContain( change.Fingerprint, session.Project.Reviewed );
    }

    [ Fact( DisplayName = "Restore Original takes the validated baseline hunk ignores correction text and undoes atomically" ) ]
    public async Task RestoreOriginal()
    {
        var ( session, comparison ) = await ReviewFixture();
        var revisionSource = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
        var original = session.Project.Before!;
        var originalBytes = original.OriginalContent;
        var assets = session.Project.After.Resources.Where( pair => pair.Key != "chapter.xhtml" ).ToArray();
        var result = await session.ReviewChangeAsync( comparison, comparison.Changes.Single(), ChangeReviewAction.RestoreOriginal, "wrong correction", ct: TestContext.Current.CancellationToken );
        Assert.True( result is { ContentChanged: true, DecisionChanged: false }, "Restore did not create exactly a content edit" );
        Assert.True( TextProjection.Build( session.Project.After!, session.Project.Options, cancellationToken: TestContext.Current.CancellationToken ).Text == comparison.Before.Text, "Restore did not use the exact baseline hunk text" );
        Assert.True( assets.All( pair => session.Project.After!.Resources[ pair.Key ].SequenceEqual( pair.Value ) ), "Restore changed unrelated package resources" );
        Assert.True( original.OriginalContent.SequenceEqual( originalBytes ), "Restore changed Original bytes" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "chapter.xhtml" ) == revisionSource, "One Undo did not restore the preceding Revision source" );
        Assert.False( session.CanUndo, "One Restore created multiple transactions" );
    }

    [ Fact( DisplayName = "An unchanged correction creates no transaction while a changed correction preserves surrounding text" ) ]
    public async Task UnchangedCorrection()
    {
        var ( session, comparison ) = await ReviewFixture();
        var change = comparison.Changes.Single();
        var revision = session.Project.After;
        var version = session.ChangeVersion;
        var unchanged = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, change.AfterText, ct: TestContext.Current.CancellationToken );
        Assert.True( unchanged is { ContentChanged: false, DecisionChanged: false }, "An unchanged correction reported a mutation" );
        Assert.True( ReferenceEquals( revision, session.Project.After )
            && session.ChangeVersion == version
            && !session.CanUndo, "An unchanged correction replaced source or history" );
        await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, "corrected", ct: TestContext.Current.CancellationToken );
        var text = TextProjection.Build( session.Project.After!, session.Project.Options, cancellationToken: TestContext.Current.CancellationToken ).Text;
        Assert.True( text == comparison.After.Text.Replace( change.AfterText, "corrected", StringComparison.Ordinal ), "Correction changed text outside the hunk" );
        Assert.True( session is { CanUndo: true, Project.Reviewed.Count: 0 }, "Applying a correction silently accepted the remaining difference" );
    }

    [ Fact( DisplayName = "Stale or forged review requests cannot change the current book decisions or Undo history" ) ]
    public async Task StaleAction()
    {
        var ( session, comparison ) = await ReviewFixture();
        var change = comparison.Changes.Single();
        foreach ( var action in Enum.GetValues<ChangeReviewAction>() )
        {
            await Assert.ThrowsAnyAsync<InvalidOperationException>( () => session.ReviewChangeAsync( comparison, change with
            {
                BeforeText = "forged"
            }, action, "replacement", ct: TestContext.Current.CancellationToken ) );
            Assert.False( session.CanUndo );
            Assert.Empty( session.Project.Reviewed );
        }

        var book = session.Project.After!;
        book.Documents.Single().Edit( dom => dom.Body!.TextContent = "Newer content" );
        var current = book.GetDocumentSource( "chapter.xhtml" );
        try
        {
            await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "An obsolete hunk was restored" );
        }
        catch ( InvalidOperationException )
        {
        }

        Assert.True( book.GetDocumentSource( "chapter.xhtml" ) == current && !session.CanUndo, "A stale hunk replaced the newer book" );
    }

    // Issue #38 (REVIEW-12): corrections, source drafts and Undo follow one pending draft policy; a cancelled review
    // action or an invalid draft changes no content and leaves no partial history. Issue #512 (TD-65): the
    // pre-cancelled token source is scoped to the calls that must observe it.
    [ Fact( DisplayName = "Cancelled review actions and invalid drafts refuse content changes without partial history" ) ]
    public async Task CancelledReview()
    {
        var ( session, comparison ) = await ReviewFixture();
        var revision = session.Project.After;
        using ( var cancellation = new CancellationTokenSource() )
        {
            await cancellation.CancelAsync();
            foreach ( var action in Enum.GetValues<ChangeReviewAction>() )
            {
                try
                {
                    await session.ReviewChangeAsync( comparison, comparison.Changes.Single(), action, "replacement", cancellation.Token );
                    Assert.Fail( "A cancelled review action completed" );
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
            await session.ReviewChangeAsync( comparison, comparison.Changes.Single(), ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "Restore accepted an invalid source draft" );
        }
        catch ( InvalidOperationException error )
        {
            Assert.True( error.Message == ErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, "chapter.xhtml" ), "The refusal did not name the invalid draft: " + error.Message );
        }

        Assert.True( ReferenceEquals( revision, session.Project.After )
            && session is { CanUndo: false, Project.Reviewed.Count: 0 }, "A refused action changed committed state" );
        Assert.True( buffer.Draft == draft, "A refused action changed the draft" );
    }

    [ Fact( DisplayName = "A correction commits valid pending drafts with it in one step after them, refuses a hunk the drafts changed, and Undo waits for drafts naming their files" ) ]
    public async Task CorrectionCommit()
    {
        var ( session, comparison ) = await ReviewFixture();
        var change = comparison.Changes.Single();
        var revisionSource = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
        var buffer = ReplaceRevisionDraftText( session, "chapter.xhtml", "omega</p>", "omega</p><p>Draft paragraph</p>" );
        Assert.True( session.DescribeHistory( null, false ).Scope == HistoryScope.PendingDrafts
            && DraftPolicy.HistoryBlocked( session.Buffers ) == ErrorText.Format( ProjectsErrors.ApplyOrDiscardTheDraftsOfBeforeUndoRedo, "chapter.xhtml" ), "Pending drafts did not hold Undo with the files named" );
        var result = await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, "corrected", ct: TestContext.Current.CancellationToken );
        var written = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
        Assert.True( result.ContentChanged
            && !buffer.Modified
            && written.Contains( "Alpha corrected omega", StringComparison.Ordinal )
            && written.Contains( "Draft paragraph", StringComparison.Ordinal ), "The correction did not commit the valid draft with it: " + written );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        var undone = session.Project.After!.GetDocumentSource( "chapter.xhtml" );
        Assert.True( undone.Contains( "Alpha revised omega", StringComparison.Ordinal )
            && undone.Contains( "Draft paragraph", StringComparison.Ordinal ), "The first Undo did not keep the committed draft: " + undone );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "chapter.xhtml" ) == revisionSource, "The second Undo did not restore the source before the draft" );
        buffer = session.Open( BookSide.Revision, "chapter.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "revised", "rewritten", StringComparison.Ordinal ) );
        var pending = buffer.Draft;
        try
        {
            await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
            Assert.Fail( "A hunk the draft changed was restored" );
        }
        catch ( InvalidOperationException error )
        {
            Assert.True( error.Message == ReviewEngineErrors.ThisChangeIsStaleCompareAgain, "The changed hunk was not refused as stale: " + error.Message );
        }

        Assert.True( buffer.Draft == pending
            && buffer.Modified
            && session.Project.After!.GetDocumentSource( "chapter.xhtml" ) == revisionSource
            && session.CanRedo, "A refused correction committed the draft or changed history" );
    }

    private static EditingSession ReviewSession( Book before, Book after, CompareOptions options ) => new( new ReviewProject
    {
        Before = before,
        After = after,
        Options = options
    } );
}
