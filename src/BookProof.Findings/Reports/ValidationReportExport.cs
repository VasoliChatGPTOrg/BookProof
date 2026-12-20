using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Findings;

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
        var output = new StringBuilder();
        output.AppendLine( FindingsText.ValidationReportTitle );
        output.AppendLine( CultureInfo.InvariantCulture, $"{report.RevisionName} · {report.Scope}" );
        output.AppendLine( ErrorText.Format( FindingsText.ValidationReportSnapshot, report.ValidatedAtUtc, report.CapturedProjectVersion, report.AtExport.CurrentProjectVersion ) );
        output.AppendLine( ErrorText.Format( FindingsText.ValidationReportSummary, report.Errors, report.Warnings ) );
        if ( report.AtExport.CommittedResultsStale )
        {
            output.AppendLine( FindingsText.ValidationReportStale );
        }
        if ( report.AtExport.HasUnvalidatedDrafts )
        {
            output.AppendLine( FindingsText.ValidationReportDrafts );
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
            output.AppendLine( FindingsText.ValidationReportNoFindings );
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
            throw new InvalidDataException( FindingsText.ChooseReportDestination );
        }

        OutputFile.ProtectInputs( path, protectedPaths,
            FindingsText.TheReportMustUseADifferentPathFromThe );
        return path;
    }

    public static async Task WriteAsync( ValidationReportDocument report, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();
        var path = ValidateDestination( destination, inputs );
        var bytes = Path.GetExtension( path ).ToLowerInvariant() switch
        {
            HtmlExtension => Encoding.UTF8.GetBytes( ToHtml( report ) ),
            TextExtension => Encoding.UTF8.GetBytes( ToText( report ) ),
            _ => JsonSerializer.SerializeToUtf8Bytes( report, ValidationReportJson.Default.ValidationReportDocument )
        };
        await OutputFile.WriteBytesAsync( path, Path.GetExtension( path ), bytes, inputs,
            FindingsText.ChooseReportDestination, FindingsText.TheReportMustUseADifferentPathFromThe, ct );
    }
}

/// <summary>The validation report's JSON, generated at build time: indented, with camel-case member names.</summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase ) ]
[ JsonSerializable( typeof( ValidationReportDocument ) ) ]
internal sealed partial class ValidationReportJson : JsonSerializerContext;
