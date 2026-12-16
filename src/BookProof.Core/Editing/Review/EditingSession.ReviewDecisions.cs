namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    private sealed record PreparedRevision( Book Book, ImmutableHashSet<string> Reviewed );

    private sealed record ReviewDecisionInputs( BookSnapshot? Original, CompareOptions Options, ImmutableHashSet<string> Reviewed )
    {
        internal async Task<PreparedRevision> PrepareAsync( Book revision, CancellationToken ct )
        {
            if ( Original is null || Reviewed.Count == 0 )
                return new( revision, [] );
            var original = await Original.RestoreAsync( ct ).ConfigureAwait( false );
            return PrepareReviewedRevision( original, revision, Options, Reviewed, ct );
        }
    }

    private sealed record ReviewDecisionContext( BookRevision Original, ImmutableHashSet<string> Current, ReviewDecisionInputs Inputs )
    {
        internal bool IsCurrent( ReviewProject project ) => Original.MatchesCurrent( project.Before ) &&
            Inputs.Options == project.Options && Current.SetEquals( project.Reviewed );
    }

    private ReviewDecisionContext CaptureReviewDecisions( CancellationToken ct, IEnumerable<string>? candidates = null )
    {
        var reviewed = candidates is null ? Project.Reviewed : candidates.ToImmutableHashSet( StringComparer.Ordinal );
        var original = reviewed.Count > 0 && Project.Before is { } before ? BookSnapshot.Capture( before, ct ) : null;
        return new( BookRevision.Capture( Project.Before ), Project.Reviewed, new( original, Project.Options, reviewed ) );
    }

    private static PreparedRevision PrepareReviewedRevision( Book original, Book revision, CompareOptions options,
        ImmutableHashSet<string> reviewed, CancellationToken ct ) => new( revision, reviewed.Count == 0 ? [] :
            MatchReviewed( reviewed, ComparisonEngine.Compare( original, revision, options, ct ) ) );

    /// <summary>Only a unique, unchanged baseline/content identity can carry a decision into a new comparison.</summary>
    private static ImmutableHashSet<string> MatchReviewed( ImmutableHashSet<string> reviewed, Comparison comparison ) => reviewed.Intersect(
        comparison.Changes
            .GroupBy( change => change.Fingerprint, StringComparer.Ordinal )
            .Where( group => group.Count() == 1 )
            .Select( group => group.Key ) );

    /// <summary>Keep only unambiguous decisions while the compared inputs still own this session.</summary>
    public bool RetainReviewed( Comparison comparison, BookRevision original, BookRevision revision )
    {
        if ( !original.MatchesCurrent( Project.Before ) || !revision.MatchesCurrent( Project.After ) )
            return false;
        var retained = MatchReviewed( Project.Reviewed, comparison );
        if ( retained.SetEquals( Project.Reviewed ) )
            return false;
        Project.ReplaceReviewed( retained );
        Touch();
        return true;
    }
}
