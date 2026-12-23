using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Preparation;

/// <summary>What a dry run did with a change it proposed: wrote it, or left it out because it, or a change it builds on, was rejected.</summary>
public enum AutomationChangeOutcome
{
    Written, Rejected, BuildsOnRejected
}

/// <summary>One proposed change of a dry run with its rule, its document and the text before and after.</summary>
public sealed record AutomationReportChange( int Stage, string RuleId, string File, string Before, string After, AutomationChangeOutcome Outcome );

/// <summary>
/// The report of one dry run of an automation plan (#429, the reference's "Export report"): every stage with its result, every
/// proposed change with its outcome, and the documents Apply would write. The book is named by its file name only, so the
/// report never discloses the folder that held it.
/// </summary>
public sealed record AutomationRunReport( string Format,
    int Version,
    string? Book,
    string? Refusal,
    ImmutableArray<AutomationStageResult> Stages,
    ImmutableArray<AutomationReportChange> Changes,
    ImmutableArray<string> ChangedFiles );

public static class AutomationRunReports
{
    public const string FormatName = "bookproof-automation-report";
    public const int CurrentVersion = 1;
    public const string FileExtension = ".json";

    public static AutomationRunReport Create( AutomationPreview preview, string? bookName )
    {
        ArgumentNullException.ThrowIfNull( preview );
        return new( FormatName,
            CurrentVersion,
            Path.GetFileName( bookName ),
            preview.Refusal,
            preview.Stages,
            [ .. preview.Changes.Select( change => new AutomationReportChange( change.Stage, change.RuleId, change.Path, change.Before, change.After, Outcome( preview, change ) ) ) ],
            [ .. preview.Files.Select( file => file.Path ) ] );
    }

    public static string Serialize( AutomationRunReport report ) => JsonSerializer.Serialize( report, AutomationRunReportJson.Default.AutomationRunReport );

    public static Task WriteAsync( AutomationRunReport report, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( report ), protectedPaths,
            PreparationText.ChooseAutomationReportDestination, PreparationText.TheAutomationReportMustUseADifferentPath, ct );

    private static AutomationChangeOutcome Outcome( AutomationPreview preview, AutomationChange change )
        => preview.Writes( change ) ? AutomationChangeOutcome.Written
            : preview.Rejected.Contains( change ) ? AutomationChangeOutcome.Rejected
            : AutomationChangeOutcome.BuildsOnRejected;
}

/// <summary>The report's JSON, generated at build time: indented, with camel-case member names and enum values.</summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    Converters = [ typeof( CamelCaseEnumConverter<AutomationStageKind> ), typeof( CamelCaseEnumConverter<AutomationChangeOutcome> ) ] ) ]
[ JsonSerializable( typeof( AutomationRunReport ) ) ]
internal sealed partial class AutomationRunReportJson : JsonSerializerContext;
