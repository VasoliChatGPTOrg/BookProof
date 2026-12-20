using System.Text.Json;
using static Vipl.BookProof.Validation.InspectionRow;

namespace Vipl.BookProof.Validation;

public interface IValidationDraft
{
    BookSide Side { get; }
    string Path { get; }
    int Revision { get; }
    bool Modified { get; }
    bool HasSyntaxError { get; }
}

public sealed record ValidationReportFinding( string Category, string Rule, string Severity, string Message, string Location, string Detail );

public sealed record ValidationReportDraft( string Path, int Revision, bool HasSyntaxError );

public sealed record ValidationReportState( long CurrentProjectVersion, bool ContentChanged, bool ProfileChanged, IReadOnlyList<ValidationReportDraft> UnvalidatedDrafts )
{
    public bool CommittedResultsStale => ContentChanged || ProfileChanged;

    public bool HasUnvalidatedDrafts => UnvalidatedDrafts.Count > 0;
}

public sealed record ValidationReportDocument( int SchemaVersion,
    string ApplicationVersion,
    string Engine,
    bool EpubCheckRun,
    DateTimeOffset ValidatedAtUtc,
    DateTimeOffset GeneratedAtUtc,
    long CapturedProjectVersion,
    string Scope,
    string RevisionName,
    string? OriginalName,
    JsonElement Profile,
    bool ValidationCompleted,
    string? Failure,
    int Errors,
    int Warnings,
    ValidationReportState AtExport,
    IReadOnlyList<ValidationReportFinding> Findings );

/// <summary>Frozen semantic validation data, independent of controls and comparison decorations.</summary>
public sealed class ValidationReportSnapshot
{
    private const int SchemaVersion = 1;
    private const string EngineName = "BookProof internal checks";
    private const string RevisionScope = "Committed revision";
    private const string AuditedScope = "Committed revision + original semantic audit";
    private readonly string _revision, _scope;
    private readonly string? _original, _failure;
    private readonly long _version;
    private readonly DateTimeOffset _validatedAt;
    private readonly JsonElement _profile;
    private readonly IReadOnlyList<ValidationReportFinding> _findings;

    private ValidationReportSnapshot( Book revision, Book? original, ValidationProfile profile, long version, IEnumerable<InspectionRow> findings, string? failure, DateTimeOffset validatedAt )
    {
        _revision = revision.Name;
        _original = original?.Name;
        _scope = original is null ? RevisionScope : AuditedScope;
        _version = version;
        _failure = failure;
        _validatedAt = validatedAt.ToUniversalTime();
        _profile = JsonSerializer.SerializeToElement( profile, ValidationJson.Default.ValidationProfile );
        ValidationReportFinding[] reported =
        [
            .. findings
                .Where( row => row.Category == IssueCategory || row.Category == ChangeCategory && row.Severity != InformationSeverity )
                .Select( row => new ValidationReportFinding( row.Category, row.Name, row.Severity, row.Value, row.Location, row.Detail ) )
        ];
        _findings = Array.AsReadOnly( reported );
    }

    public static ValidationReportSnapshot Capture( Book revision, Book? original, ValidationProfile profile, long version, IEnumerable<InspectionRow> findings, string? failure = null, DateTimeOffset? validatedAt = null )
        => new( revision, original, profile, version, findings, failure, validatedAt ?? DateTimeOffset.UtcNow );

    public ValidationReportDocument Export( string applicationVersion, long currentVersion, bool contentChanged, bool profileChanged, IEnumerable<IValidationDraft> buffers, DateTimeOffset? generatedAt = null )
    {
        ValidationReportDraft[] pending =
        [
            .. buffers
                .Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } )
                .Select( buffer => new ValidationReportDraft( buffer.Path, buffer.Revision, buffer.HasSyntaxError ) )
        ];
        var drafts = Array.AsReadOnly( pending );
        return new( SchemaVersion,
            applicationVersion,
            EngineName,
            false,
            _validatedAt,
            ( generatedAt ?? DateTimeOffset.UtcNow ).ToUniversalTime(),
            _version,
            _scope,
            _revision,
            _original,
            _profile,
            _failure is null,
            _failure,
            _findings.Count( finding => finding.Severity == ErrorSeverity ),
            _findings.Count( finding => finding.Severity == WarningSeverity ),
            new( currentVersion, contentChanged, profileChanged, drafts ),
            _findings );
    }
}
