using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>How a difference stands in review; Restored differences left the comparison when their original text came back.</summary>
public enum ChangeReviewStatus
{
    Unresolved, Reviewed, Skipped, Restored
}

/// <summary>Scanned-page evidence for a difference: the verified page and whether a reference rectangle was drawn on it.</summary>
public sealed record ComparisonReviewPdfEvidence( int Page, bool HasRegion, DateTimeOffset RecordedAt );

/// <summary>
/// One difference by its stable fingerprint. File is the EPUB resource path inside the book; the excerpts hold the compared text
/// and its surrounding Original context. Restored rows keep only their identity because their text no longer differs.
/// </summary>
public sealed record ComparisonReviewRow( string Id, int? Number, ChangeReviewStatus Status, string? Kind, string? File,
    string? Before, string? After, string? Context, ComparisonReviewPdfEvidence? Pdf );

/// <summary>
/// A comparison review report, distinct from EPUB validation reports. Sources are named by file name only, so the report never
/// discloses the folders that held them.
/// </summary>
public sealed record ComparisonReviewReport( string Format,
    int Version,
    string? Original,
    string? Revision,
    string? Pdf,
    TextScope Scope,
    DiffGranularity Granularity,
    int Unresolved,
    int Reviewed,
    int Skipped,
    int Restored,
    ImmutableArray<ComparisonReviewRow> Rows );

public static class ComparisonReviewReports
{
    public const string FormatName = "bookproof-comparison-review";
    public const int CurrentVersion = 1;
    public const string FileExtension = ".json";

    /// <summary>Original characters shown on each side of a difference in its context excerpt.</summary>
    private const int ContextLength = 40;

    /// <summary>
    /// The current differences in comparison order with their decisions, followed by the restored identities. A reviewed decision
    /// wins over a skip, and a restored identity that still differs is reported by its current decision instead.
    /// </summary>
    public static ComparisonReviewReport Create( Comparison comparison, ReviewProject project, IReadOnlyCollection<string> skipped, IReadOnlyCollection<string> restored )
    {
        var skips = skipped.ToHashSet( StringComparer.Ordinal );
        var evidence = project.PdfVerifications
            .GroupBy( verification => verification.Fingerprint, StringComparer.Ordinal )
            .ToDictionary( group => group.Key, group => group.MaxBy( verification => verification.RecordedAt )!, StringComparer.Ordinal );
        var current = comparison.Changes
            .Select( change => Row( comparison, change, Status( change.Fingerprint, project.Reviewed, skips ), evidence.GetValueOrDefault( change.Fingerprint ) ) )
            .ToArray();
        var listed = current.Select( row => row.Id ).ToHashSet( StringComparer.Ordinal );
        var gone = restored
            .Where( fingerprint => listed.Add( fingerprint ) )
            .Select( fingerprint => new ComparisonReviewRow( fingerprint, null, ChangeReviewStatus.Restored, null, null, null, null, null, null ) );
        ImmutableArray<ComparisonReviewRow> rows = [ .. current, .. gone ];
        return new( FormatName,
            CurrentVersion,
            FileName( project.Before?.Name ),
            FileName( project.After?.Name ),
            FileName( project.PdfName ),
            comparison.Options.Scope,
            comparison.Options.Granularity,
            Count( ChangeReviewStatus.Unresolved ),
            Count( ChangeReviewStatus.Reviewed ),
            Count( ChangeReviewStatus.Skipped ),
            Count( ChangeReviewStatus.Restored ),
            rows );
        int Count( ChangeReviewStatus status ) => rows.Count( row => row.Status == status );
    }

    public static string Serialize( ComparisonReviewReport report ) => JsonSerializer.Serialize( report, ComparisonReviewReportJson.Default.ComparisonReviewReport );

    public static Task WriteAsync( ComparisonReviewReport report, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( report ), protectedPaths,
            ErrorText.ChooseComparisonReviewReportDestination, ErrorText.TheComparisonReviewReportMustUseADifferentPath, ct );

    private static ChangeReviewStatus Status( string fingerprint, IReadOnlySet<string> reviewed, IReadOnlySet<string> skipped )
        => reviewed.Contains( fingerprint ) ? ChangeReviewStatus.Reviewed
            : skipped.Contains( fingerprint ) ? ChangeReviewStatus.Skipped
            : ChangeReviewStatus.Unresolved;

    private static ComparisonReviewRow Row( Comparison comparison, TextChange change, ChangeReviewStatus status, PdfVerification? verification )
    {
        var text = comparison.Before.Text;
        var start = Math.Max( 0, change.BeforeStart - ContextLength );
        var end = Math.Min( text.Length, change.BeforeStart + change.BeforeLength + ContextLength );
        var pdf = verification is null ? null : new ComparisonReviewPdfEvidence( verification.Page, verification.Region is not null, verification.RecordedAt );
        return new( change.Fingerprint, change.Number, status, change.Kind, comparison.FileOf( change )?.Path,
            change.BeforeText, change.AfterText, text[ start .. end ], pdf );
    }

    private static string? FileName( string? name ) => name is null ? null : Path.GetFileName( name );
}

/// <summary>The comparison review report's JSON, generated at build time: indented, with camel-case member names and enum values.</summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    Converters = [ typeof( CamelCaseEnumConverter<ChangeReviewStatus> ), typeof( CamelCaseEnumConverter<TextScope> ), typeof( CamelCaseEnumConverter<DiffGranularity> ) ] ) ]
[ JsonSerializable( typeof( ComparisonReviewReport ) ) ]
internal sealed partial class ComparisonReviewReportJson : JsonSerializerContext;

/// <summary>Writes an enum value by its camel-case member name; a generated JSON contract names its converters by type.</summary>
internal sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>( JsonNamingPolicy.CamelCase ) where TEnum : struct, Enum;
