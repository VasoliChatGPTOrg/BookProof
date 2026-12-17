namespace Vipl.BookProof.ReviewEngine;

public static partial class ReviewEdits
{
    public static Task ReplaceChangeAsync( this EditingSession session, Comparison comparison, TextChange change, string replacement, CancellationToken ct = default )
        => session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, replacement, ct );

    public static void MarkReviewed( this EditingSession session, TextChange change, bool reviewed ) =>
        session.MarkReviewedFingerprint( change.Fingerprint, reviewed );

    public static void Register() => EditingSession.RegisterReviewMatcher( MatchRevision );

    private static ImmutableHashSet<string> MatchRevision( Book original, Book revision, CompareOptions options,
        ImmutableHashSet<string> reviewed, CancellationToken ct ) =>
        MatchReviewed( reviewed, ComparisonEngine.Compare( original, revision, options, ct ) );

    /// <summary>Only a unique, unchanged baseline/content identity can carry a decision into a new comparison.</summary>
    private static ImmutableHashSet<string> MatchReviewed( ImmutableHashSet<string> reviewed, Comparison comparison ) => reviewed.Intersect(
        comparison.Changes
            .GroupBy( change => change.Fingerprint, StringComparer.Ordinal )
            .Where( group => group.Count() == 1 )
            .Select( group => group.Key ) );

    /// <summary>Keep only unambiguous decisions while the compared inputs still own this session.</summary>
    public static bool RetainReviewed( this EditingSession session, Comparison comparison, BookRevision original, BookRevision revision )
    {
        if ( !original.MatchesCurrent( session.Project.Before ) || !revision.MatchesCurrent( session.Project.After ) )
            return false;
        var retained = MatchReviewed( session.Project.Reviewed, comparison );
        if ( retained.SetEquals( session.Project.Reviewed ) )
            return false;
        session.ReplaceReviewDecisions( retained );
        return true;
    }
}
