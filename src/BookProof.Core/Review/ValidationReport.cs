using static Vipl.BookProof.Core.InspectionRow;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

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
        _profile = JsonSerializer.SerializeToElement( profile, ProjectJson.Default.ValidationProfile );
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

    public ValidationReportDocument Export( string applicationVersion, long currentVersion, bool contentChanged, bool profileChanged, IEnumerable<SourceBuffer> buffers, DateTimeOffset? generatedAt = null )
    {
        ValidationReportDraft[] pending =
        [
            .. buffers
                .Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } )
                .Select( buffer => new ValidationReportDraft( buffer.Path, buffer.Revision, buffer.Error is not null ) )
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

public static class ValidationReportExport
{
    public const string FileExtension = ".json";
    public const string HtmlExtension = ".html";

    public const string TextExtension = ".txt";

    /// <summary>The report formats a destination may name: JSON, standalone HTML and plain text.</summary>
    private static readonly string[] Extensions = [ FileExtension, HtmlExtension, TextExtension ];

    public static string ToJson( ValidationReportDocument report ) => JsonSerializer.Serialize( report, ValidationReportJson.Default.ValidationReportDocument );

    public static string ToHtml( ValidationReportDocument report ) => ValidationReportHtml.Render( report );

    public static string ToText( ValidationReportDocument report )
    {
        var output = new System.Text.StringBuilder();
        output.AppendLine( ErrorText.ValidationReportTitle );
        output.AppendLine( CultureInfo.InvariantCulture, $"{report.RevisionName} · {report.Scope}" );
        output.AppendLine( ErrorText.Format( ErrorText.ValidationReportSnapshot, report.ValidatedAtUtc, report.CapturedProjectVersion, report.AtExport.CurrentProjectVersion ) );
        output.AppendLine( ErrorText.Format( ErrorText.ValidationReportSummary, report.Errors, report.Warnings ) );
        if ( report.AtExport.CommittedResultsStale )
        {
            output.AppendLine( ErrorText.ValidationReportStale );
        }
        if ( report.AtExport.HasUnvalidatedDrafts )
        {
            output.AppendLine( ErrorText.ValidationReportDrafts );
            foreach ( var draft in report.AtExport.UnvalidatedDrafts )
            {
                output.AppendLine( draft.Path );
            }
        }
        output.AppendLine();
        if ( report.Failure is { } failure )
        {
            output.AppendLine( failure );
        }
        else if ( report.Findings.Count == 0 )
        {
            output.AppendLine( ErrorText.ValidationReportNoFindings );
        }
        foreach ( var finding in report.Findings )
        {
            output.AppendLine( CultureInfo.InvariantCulture, $"{finding.Severity} · {finding.Rule} · {finding.Location}" );
            output.AppendLine( finding.Message );
            if ( !string.IsNullOrWhiteSpace( finding.Detail ) )
            {
                output.AppendLine( finding.Detail );
            }
            output.AppendLine();
        }
        return output.ToString();
    }

    public static string ValidateDestination( string destination, IEnumerable<string?> protectedPaths )
    {
        var path = Path.GetFullPath( destination );
        if ( !Extensions.Contains( Path.GetExtension( path ), StringComparer.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( ErrorText.ChooseReportDestination );
        }

        OutputFile.ProtectInputs( path, protectedPaths,
            ErrorText.TheReportMustUseADifferentPathFromThe );
        return path;
    }

    public static async Task WriteAsync( ValidationReportDocument report, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();
        var path = ValidateDestination( destination, inputs );
        var bytes = Path.GetExtension( path ).ToLowerInvariant() switch
        {
            HtmlExtension => System.Text.Encoding.UTF8.GetBytes( ToHtml( report ) ),
            TextExtension => System.Text.Encoding.UTF8.GetBytes( ToText( report ) ),
            _ => JsonSerializer.SerializeToUtf8Bytes( report, ValidationReportJson.Default.ValidationReportDocument )
        };
        await OutputFile.WriteAsync( path, stream => stream.WriteAsync( bytes, ct ).AsTask(),
            () => ValidateDestination( path, inputs ), ct );
    }
}

/// <summary>The validation report's JSON, generated at build time: indented, with camel-case member names.</summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase ) ]
[ JsonSerializable( typeof( ValidationReportDocument ) ) ]
internal sealed partial class ValidationReportJson : JsonSerializerContext;
