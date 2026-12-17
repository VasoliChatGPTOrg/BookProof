namespace Vipl.BookProof.Validation;

public enum ValidationPhase
{
    NoRevision, Failed, Pending, Drafts, Stale, Current
}

public readonly record struct FindingCounts( int Errors, int Warnings, int Suggestions )
{
    internal static FindingCounts For( ImmutableArray<InspectionRow> findings ) => For( findings.Select( row => row.Level ) );

    public static FindingCounts For( IEnumerable<FindingLevel> levels )
    {
        var errors = 0;
        var warnings = 0;
        var suggestions = 0;
        foreach ( var level in levels )
        {
            switch ( level )
            {
                case FindingLevel.Error:
                    errors ++;
                    break;
                case FindingLevel.Warning:
                    warnings ++;
                    break;
                case FindingLevel.Suggestion:
                default:
                    suggestions ++;
                    break;
            }
        }
        return new( errors, warnings, suggestions );
    }
}

/// <summary>Owns immutable findings and whether they include the semantic audit against an original.</summary>
public sealed class ValidationCheck
{
    public const long UnvalidatedVersion = - 1;

    public bool AuditsOriginal { get; }
    public string? Profile { get; }
    public long Version { get; }
    public ImmutableArray<InspectionRow> Issues { get; }
    public FindingCounts Counts { get; }

    /// <summary>How many findings each rule family lists, for the families that list any, in family order.</summary>
    public ImmutableArray<RuleFamilyCount> FamilyCounts { get; }

    public string? Failure { get; }
    public ValidationReportSnapshot? Report { get; }

    public ValidationCheck( bool auditsOriginal = false,
        string? profile = null,
        long version = UnvalidatedVersion,
        IEnumerable<InspectionRow>? findings = null,
        string? failure = null,
        ValidationReportSnapshot? report = null )
    {
        AuditsOriginal = auditsOriginal;
        Profile = profile;
        Version = version;
        Issues = findings?.ToImmutableArray() ?? [];
        Counts = FindingCounts.For( Issues );
        FamilyCounts = RuleFamilyCount.For( Issues );
        Failure = failure;
        Report = report;
    }

    public bool BlocksExport( ValidationProfile profile ) => Failure is not null || profile.BlockExportOnErrors && Counts.Errors > 0;

    public InspectionRow? FirstError => Issues.FirstOrDefault( row => row is { Level: FindingLevel.Error, Source: not null } )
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
