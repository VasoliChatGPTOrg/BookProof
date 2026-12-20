using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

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

    public delegate ImmutableHashSet<string> ReviewMatcher( Book original, Book revision, CompareOptions options,
        ImmutableHashSet<string> reviewed, CancellationToken ct );

    private static ReviewMatcher? _matcher;

    public static void RegisterReviewMatcher( ReviewMatcher matcher )
    {
        ArgumentNullException.ThrowIfNull( matcher );
        if ( Interlocked.CompareExchange( ref _matcher, matcher, null ) is { } existing && existing != matcher )
        {
            throw new InvalidOperationException( nameof( ReviewMatcher ) );
        }
    }

    private static PreparedRevision PrepareReviewedRevision( Book original, Book revision, CompareOptions options,
        ImmutableHashSet<string> reviewed, CancellationToken ct ) =>
        new( revision, Volatile.Read( ref _matcher )?.Invoke( original, revision, options, reviewed, ct ) ?? reviewed );

    public void ReplaceReviewDecisions( ImmutableHashSet<string> decisions )
    {
        Project.ReplaceReviewed( decisions );
        Touch();
    }

    public int AcceptReviewDecisions( IEnumerable<string> fingerprints, CancellationToken ct )
    {
        var flags = fingerprints.Distinct( StringComparer.Ordinal ).Where( fingerprint => !Project.Reviewed.Contains( fingerprint ) )
            .Select( fingerprint => new ReviewFlag( fingerprint, false ) ).ToImmutableArray();
        if ( flags.IsEmpty )
            return 0;
        var revision = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        _history.Push( Capture( revision, ct ) with
        {
            ReviewFlags = flags
        } );
        ReplaceReviewDecisions( Project.Reviewed.Union( flags.Select( flag => flag.Fingerprint ) ) );
        return flags.Length;
    }
}
