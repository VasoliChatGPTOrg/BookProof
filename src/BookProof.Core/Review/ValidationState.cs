namespace BookProof.Core;

public enum ValidationPhase
{
    NoRevision, Failed, Pending, Drafts, Stale, Current
}

public readonly record struct FindingCounts( int Errors, int Warnings, int Suggestions )
{
    internal static FindingCounts For( ImmutableArray<InspectionRow> findings )
    {
        var errors = findings.Count( row => row.Level == FindingLevel.Error );
        var warnings = findings.Count( row => row.Level == FindingLevel.Warning );
        return new( errors, warnings, findings.Length - errors - warnings );
    }
}

/// <summary>Owns immutable findings; book references identify their captured provenance.</summary>
public sealed class ValidationCheck
{
    public const long UnvalidatedVersion = - 1;

    public Book? Revision { get; }
    public Book? Original { get; }
    public string? Profile { get; }
    public long Version { get; }
    public ImmutableArray<InspectionRow> Issues { get; }
    public FindingCounts Counts { get; }
    public string? Failure { get; }
    public ValidationReportSnapshot? Report { get; }

    public ValidationCheck( Book? Revision = null,
        Book? Original = null,
        string? Profile = null,
        long Version = UnvalidatedVersion,
        IEnumerable<InspectionRow>? Findings = null,
        string? Failure = null,
        ValidationReportSnapshot? Report = null )
    {
        this.Revision = Revision;
        this.Original = Original;
        this.Profile = Profile;
        this.Version = Version;
        Issues = Findings?.ToImmutableArray() ?? [];
        Counts = FindingCounts.For( Issues );
        this.Failure = Failure;
        this.Report = Report;
    }

    public bool BlocksExport( ValidationProfile profile ) => Failure is not null || profile.BlockExportOnErrors && Counts.Errors > 0;

    public InspectionRow? FirstError => Issues.FirstOrDefault( row => row.Level == FindingLevel.Error && row.Source is not null )
        ?? Issues.FirstOrDefault( row => row.Level == FindingLevel.Error );
}

public readonly record struct ValidationState( ValidationCheck Check, bool HasRevision, bool ContentChanged, bool ProfileChanged, int PendingDrafts, int InvalidDrafts )
{
    public ValidationPhase Phase => this switch
    {
        { HasRevision: false } => ValidationPhase.NoRevision,
        { Check.Failure: not null } => ValidationPhase.Failed,
        { Check.Version: < 0 } => ValidationPhase.Pending,
        { PendingDrafts: > 0 } => ValidationPhase.Drafts,
        { ContentChanged: true } or { ProfileChanged: true } => ValidationPhase.Stale,
        _ => ValidationPhase.Current
    };

    public bool IsStale => Phase is not ( ValidationPhase.NoRevision or ValidationPhase.Current );
}
