namespace Vipl.BookProof.Findings;

/// <summary>Where the latest run of one source stands; a cancelled or superseded run leaves the last published result in place.</summary>
public enum FindingsRunState
{
    Running, Completed, Failed, Cancelled, Superseded
}

/// <summary>
/// The input a run checks: the editing session, the committed book versions and settings, and the session's draft version.
/// Proofing and accessibility read the revision and its drafts. Validation reads both committed books.
/// </summary>
public sealed record FindingsInput( EditingSession Context, Book? Revision, long DraftVersion )
{
    private BookRevision OriginalContent { get; } = BookRevision.Capture( Context.Project.Before );

    private BookRevision RevisionContent { get; } = BookRevision.Capture( Revision );

    private ValidationProfile Profile { get; } = Context.Project.Profile;

    private ImmutableArray<( SourceBuffer Buffer, int Version )> Drafts { get; } = [ .. RevisionDrafts( Context ) ];

    public static FindingsInput Of( EditingSession session ) => new( session, session.Project.After, session.ChangeVersion );

    private bool RevisionIsCurrent => RevisionContent.MatchesCurrent( Context.Project.After );

    private bool DraftsAreCurrent => Drafts.SequenceEqual( RevisionDrafts( Context ) );

    /// <summary>Whether this result still permits actions. A proofing ignore rule can change without editing the source.</summary>
    internal bool CanAct( FindingSource source ) => source == FindingSource.Validation ? IsCurrent( source ) : RevisionIsCurrent && DraftsAreCurrent;

    /// <summary>Whether the inputs used by this type of check still match the editing session.</summary>
    public bool IsCurrent( FindingSource source )
    {
        var project = Context.Project;
        return RevisionIsCurrent && ( source == FindingSource.Validation
            ? OriginalContent.MatchesCurrent( project.Before ) && Profile == project.Profile
            : DraftVersion == Context.ChangeVersion && DraftsAreCurrent );
    }

    private static IEnumerable<( SourceBuffer Buffer, int Version )> RevisionDrafts( EditingSession session ) => session.Buffers
        .Where( buffer => buffer is { Modified: true, Side: BookSide.Revision } )
        .Select( buffer => ( buffer, buffer.Revision ) );
}

/// <summary>
/// One started run of a source, numbered in the order runs start. Only the latest run of a source and context can publish,
/// so an older run that finishes late, or one that was cancelled, never replaces a newer result.
/// </summary>
public sealed record FindingsRun( FindingSource Source, FindingsInput Input, long Number )
{
    public FindingId Id( int ordinal ) => new( Source, Number, ordinal );
}

/// <summary>
/// The immutable result of one run: its findings with their resolutions and, when the service failed, its failure. A new
/// resolution makes a new snapshot of the same run, so every consumer reads one consistent result.
/// </summary>
public sealed record FindingsSnapshot( FindingsRun Run, ImmutableArray<Finding> Findings, string? Failure = null )
{
    /// <summary>The exact check behind the validation rows, including a check that found no issues.</summary>
    internal ValidationCheck? Check { get; private init; }

    /// <summary>Invalid spine drafts omitted from this audit. An empty partial audit cannot certify a clean book.</summary>
    public int ExcludedDrafts { get; internal init; }

    public FindingSource Source => Run.Source;

    public FindingsInput Input => Run.Input;

    internal bool CanAct => Failure is null && Input.CanAct( Source );

    /// <summary>The open findings by severity. Failed runs contribute no findings to the counts.</summary>
    public FindingCounts Counts => FindingCounts.For( OpenLevels );

    /// <summary>The findings of a successful run that no one has accepted or ignored yet.</summary>
    public ImmutableArray<Finding> Open => [ .. OpenFindings ];

    internal IEnumerable<FindingLevel> OpenLevels => OpenFindings.Select( finding => finding.Severity );

    private IEnumerable<Finding> OpenFindings => Failure is null ? Findings.Where( finding => finding.Resolution == FindingResolution.Open ) : [];

    public static FindingsSnapshot ForValidation( FindingsRun run, ValidationCheck check ) =>
        new( run, [ .. check.Issues.Select( ( row, index ) => new ValidationFinding( run.Id( index ), row ) ) ], check.Failure )
        {
            Check = check
        };

    /// <summary>The open findings of a proofing run followed by the findings resolved since its check, which stay listed.</summary>
    public static FindingsSnapshot ForProofing( FindingsRun run, IEnumerable<ProofingDiagnostic> open,
        IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )> resolved ) =>
        new( run,
            [ .. open
                .Select( diagnostic => ( Diagnostic: diagnostic, Resolution: FindingResolution.Open ) )
                .Concat( resolved )
                .Select( ( item, index ) => new ProofingFinding( run.Id( index ), item.Diagnostic )
            {
                Resolution = item.Resolution
            } ) ] );

    public static FindingsSnapshot ForAccessibility( FindingsRun run, IEnumerable<AccessibilityFinding> findings ) =>
        new( run, [ .. findings.Select( ( finding, index ) => new AccessibilityAuditFinding( run.Id( index ), finding ) ) ] );

    /// <summary>The identity and built-in evidence of each finding must belong to its row in this run.</summary>
    internal bool HasRunIdentities()
    {
        if ( Findings.IsDefault )
            return false;

        for ( var index = 0; index < Findings.Length; index ++ )
        {
            if ( Findings[ index ] is not { } finding || finding.Id != Run.Id( index ) || !MatchesSource( finding ) )
                return false;
        }

        return true;
    }

    private static bool MatchesSource( Finding finding ) => finding switch
    {
        ValidationFinding => finding.Source == FindingSource.Validation,
        ProofingFinding => finding.Source == FindingSource.Proofing,
        AccessibilityAuditFinding => finding.Source == FindingSource.Accessibility,
        _ => true
    };

    /// <summary>A resolution leaves the finding at its original ordinal with the same evidence and anchor.</summary>
    internal bool RecordsResolutionsOf( FindingsSnapshot current )
    {
        if ( !ReferenceEquals( Run, current.Run ) || Failure is not null || Findings.IsDefault || Findings.Length != current.Findings.Length )
            return false;

        var changed = false;
        for ( var index = 0; index < Findings.Length; index ++ )
        {
            var before = current.Findings[ index ];
            var after = Findings[ index ];
            if ( before == after )
                continue;
            if ( before.Resolution != FindingResolution.Open || after is not { Resolution: FindingResolution.Accepted or FindingResolution.Ignored } )
                return false;

            if ( !before.MatchesEvidence( after ) )
                return false;
            changed = true;
        }

        return changed;
    }

    /// <summary>This result with the given findings resolved; a finding that is not open keeps its resolution.</summary>
    public FindingsSnapshot Resolve( IEnumerable<FindingId> ids, FindingResolution resolution )
    {
        var chosen = ids.ToHashSet();
        return this with
        {
            Findings = [ .. Findings.Select( finding => finding.Resolution == FindingResolution.Open && chosen.Contains( finding.Id ) ? finding with
            {
                Resolution = resolution
            } : finding ) ]
        };
    }
}
