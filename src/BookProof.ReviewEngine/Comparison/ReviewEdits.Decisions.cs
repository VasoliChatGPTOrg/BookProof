namespace Vipl.BookProof.ReviewEngine;

public static partial class ReviewEdits
{
    extension( EditingSession session )
    {
        public void MarkReviewed( TextChange change, bool reviewed ) =>
            session.MarkReviewedFingerprint( change.Fingerprint, reviewed );

        /// <summary>Keep only unambiguous decisions while the compared inputs still own this session.</summary>
        public bool RetainReviewed( Comparison comparison, BookRevision original, BookRevision revision )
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

    public static void Register() => EditingSession.RegisterReviewMatcher( MatchRevision );

    private static ImmutableHashSet<string> MatchRevision( Book original, Book revision, CompareOptions options,
        ImmutableHashSet<string> reviewed, CancellationToken ct ) =>
        MatchReviewed( reviewed, ComparisonEngine.Compare( original, revision, options, ct ) );

    /// <summary>
    /// Only a unique, unchanged baseline/content identity can carry a decision into a new comparison. A decision of an earlier
    /// version about the same text takes over the identity that the text has now, also when that version showed it in parts.
    /// </summary>
    private static ImmutableHashSet<string> MatchReviewed( ImmutableHashSet<string> reviewed, Comparison comparison )
    {
        return [ .. comparison.Changes
            .GroupBy( change => change.Fingerprint, StringComparer.Ordinal )
            .Where( group => group.Count() == 1 )
            .Select( group => group.Single() )
            .Where( change => Decided( change ) || comparison.FormerParts.GetValueOrDefault( change.Fingerprint ) is { Count: > 0 } parts && parts.All( Decided ) )
            .Select( change => change.Fingerprint ) ];

        bool Decided( TextChange change ) => reviewed.Contains( change.Fingerprint ) || change.FormerFingerprint is { } former && reviewed.Contains( former );
    }
}
