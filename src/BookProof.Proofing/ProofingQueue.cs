namespace Vipl.BookProof.Proofing;

public sealed record ProofingRange( int Anchor, int Active, Func<bool> IsCurrent );

public sealed record ProofingScope( EditingSession Session, Book Book, long Version, ProofingScopeKind Kind, string? Path,
    ProofingRange? Selection, ScopedProofingSource[] Sources, string Label )
{
    public FindingsInput Input => new( Session, Book, Version );

    public bool IsCurrent( EditingSession session ) =>
        ReferenceEquals( Session, session ) && ReferenceEquals( Book, session.Project.After ) && Version == session.ChangeVersion;

    public ProofingIgnoreRule? IgnoreRule( ProofingDiagnostic issue )
    {
        if ( issue.MatchText is not { } text )
            return null;
        return new( issue.OcrArtifact,
            text,
            issue.Language,
            Kind,
            Kind == ProofingScopeKind.Book ? null : issue.Path,
            Selection is null ? null : Math.Min( Selection.Anchor, Selection.Active ),
            Selection is null ? null : Math.Max( Selection.Anchor, Selection.Active ),
            issue.Kind );
    }

    public ProofingScan Scan => new( Sources, Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value );
}

/// <summary>
/// A captured view of the current proofing check and the registry result it published. The findings and their
/// resolutions belong to <see cref="Results"/>: an accepted finding (its range is the replacement's range in the corrected
/// text) or an ignored one stays listed with its status until the next check. The queue is current only while the
/// registry still publishes that result.
/// </summary>
public sealed record ProofingQueue( ProofingScope Request, ProofingSettings Settings, FindingsSnapshot Results, bool Live, ProofingProviders? Providers )
{
    public IEnumerable<ProofingFinding> Findings => Results.Findings.OfType<ProofingFinding>();

    /// <summary>Whether both reads have the same inputs and the same publication, including its resolutions.</summary>
    public bool SameVersion( ProofingQueue? current ) => current is not null && ReferenceEquals( Request, current.Request ) && ReferenceEquals( Results, current.Results );

    /// <summary>A confirmation belongs to the exact scan that opened it. A batch can start without a selected row.</summary>
    public bool MatchesConfirmation( ProofingQueue? current, ProofingDiagnostic? startedFrom, ProofingDiagnostic? active ) =>
        SameVersion( current ) && ( startedFrom is null || active == startedFrom );

    /// <summary>The findings still to correct, in the order the check reported them.</summary>
    public ImmutableArray<ProofingDiagnostic> Open => [ .. Findings.Where( finding => finding.Resolution == FindingResolution.Open ).Select( finding => finding.Diagnostic ) ];

    /// <summary>The findings accepted or ignored since the check, with their resolutions.</summary>
    public IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )> Resolved =>
        Findings.Where( finding => finding.Resolution != FindingResolution.Open ).Select( finding => ( finding.Diagnostic, finding.Resolution ) );

    /// <summary>The registry finding of a listed diagnostic, preferring the open one when an equal finding was resolved too.</summary>
    public ProofingFinding? Find( ProofingDiagnostic diagnostic ) =>
        Findings.Where( finding => finding.Diagnostic == diagnostic ).OrderBy( finding => finding.Resolution ).FirstOrDefault();

    /// <summary>
    /// The findings the table lists: the registry result's open findings and those accepted or ignored since the check, in
    /// source order, narrowed by the kind and text filters. The Unresolved filter leaves out the accepted and ignored ones.
    /// After the checked text changed, the rows are stale until the next check.
    /// </summary>
    public ImmutableArray<ProofingFindingRow> Listed( ProofingFilters settings, Func<ProofingDiagnostic, bool> knownTerm )
    {
        var search = settings.Search?.Trim() ?? "";
        var stale = !Request.IsCurrent( Request.Session );
        var sourceOrder = Request.Sources
            .Select( ( source, index ) => ( source.Path, index ) )
            .ToDictionary( item => item.Path, item => item.index, StringComparer.Ordinal );
        return [ .. Findings
            .Where( finding => settings.Includes( Request.Session.Workspace, finding.Diagnostic, finding.Resolution == FindingResolution.Open ) )
            .Select( finding => new ProofingFindingRow( finding.Diagnostic, finding.Resolution, stale ) )
            .Where( row => ProofingIssuesPanel.Matches( row, search ) && !knownTerm( row.Finding ) )
            .OrderBy( row => sourceOrder.GetValueOrDefault( row.Finding.Path ) )
            .ThenBy( row => row.Finding.Range.Offset ) ];
    }
}
