using Vipl.BookProof.ReviewEngine.Localization;

namespace Vipl.BookProof.ReviewEngine;

public static partial class ReviewEdits
{
    extension( EditingSession session )
    {
        public ReviewBatchPreview PreviewAcceptBatch( Comparison comparison, IEnumerable<TextChange> visible, ReviewBatchScope scope, ComparedFile? file = null )
        {
            if ( !Enum.IsDefined( scope ) )
            {
                throw new ArgumentOutOfRangeException( nameof( scope ) );
            }

            if ( scope == ReviewBatchScope.SelectedFile && file is null )
            {
                throw new BookOperationRefusedException( ReviewEngineErrors.ReviewBatchNeedsFile );
            }

            var candidates = ( scope == ReviewBatchScope.WholeBook ? comparison.Changes : visible ).DistinctBy( change => change.Fingerprint ).ToArray();
            var known = comparison.Changes.ToDictionary( change => change.Fingerprint, StringComparer.Ordinal );
            if ( comparison.Options != session.Project.Options || candidates.Any( change => !known.TryGetValue( change.Fingerprint, out var expected ) || expected != change ) )
            {
                throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeIsStaleCompareAgain );
            }

            var targets = candidates
                .Select( change => new ReviewBatchTarget( change, comparison.FileOf( change ), session.Project.Reviewed.Contains( change.Fingerprint ) ) )
                .Where( target => scope != ReviewBatchScope.SelectedFile || target.File == file )
                .ToImmutableArray();
            return new( session.ChangeVersion, comparison.Options, scope, scope == ReviewBatchScope.SelectedFile ? file : null, comparison.Changes.Count, targets );
        }

        /// <summary>Validates the entire approved set before recording one decision transaction; book and draft objects stay intact.</summary>
        public async Task<ReviewBatchResult> AcceptBatchAsync( ReviewBatchPreview preview, CancellationToken ct = default )
        {
            ct.ThrowIfCancellationRequested();
            if ( preview.Version != session.ChangeVersion || preview.Options != session.Project.Options || !Enum.IsDefined( preview.Scope ) || preview.Targets.IsDefault ||
                preview is { Scope: ReviewBatchScope.SelectedFile, File: null } ||
                preview.Targets.Select( target => target.Change.Fingerprint ).Distinct( StringComparer.Ordinal ).Count() != preview.Targets.Length )
            {
                throw new BookOperationRefusedException( ReviewEngineErrors.ReviewBatchIsStale );
            }

            var context = CaptureReviewContext( session, ct );
            var inputs = context.Inputs;
            await Task.Run( () => ValidateReviewBatchAsync( inputs, preview, ct ), ct );
            ct.ThrowIfCancellationRequested();
            if ( !context.IsCurrent( session ) )
            {
                throw new BookOperationRefusedException( ReviewEngineErrors.ReviewBatchIsStale );
            }

            var count = session.AcceptReviewDecisions( preview.Targets.Select( target => target.Change.Fingerprint ), ct );
            return new( count, preview.Targets.Length - count );
        }
    }

    private static async Task ValidateReviewBatchAsync( ReviewBooksSnapshot inputs, ReviewBatchPreview preview, CancellationToken ct )
    {
        var comparison = await RestoreReviewComparisonAsync( inputs, ct ).ConfigureAwait( false );
        var known = comparison.Changes.ToDictionary( change => change.Fingerprint, StringComparer.Ordinal );
        if ( preview.Scope == ReviewBatchScope.WholeBook && preview.Targets.Length != known.Count )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ReviewBatchIsStale );
        }
        foreach ( var target in preview.Targets )
        {
            ct.ThrowIfCancellationRequested();
            var current = RequireReviewTarget( known, target.Change.Fingerprint );
            var file = comparison.FileOf( current );
            if ( file != target.File || preview.Scope == ReviewBatchScope.SelectedFile && ( preview.File is null || file != preview.File ) )
            {
                throw new BookOperationRefusedException( ReviewEngineErrors.ReviewBatchIsStale );
            }
        }
    }
}
