using System.Globalization;
using System.Net;
using System.Text;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Findings;

internal static class ValidationReportHtml
{
    /// <summary>The report's markup is a file format; its text arrives already localized, so nothing here formats by locale.</summary>
    private static readonly CultureInfo Markup = CultureInfo.InvariantCulture;

    internal static string Render( ValidationReportDocument report )
    {
        var title = Encode( FindingsText.ValidationReportTitle );
        var html = new StringBuilder();
        html.Append( Markup, $"<!doctype html><html lang=\"{Encode( CultureInfo.CurrentUICulture.Name )}\"><head><meta charset=\"utf-8\"><title>{title}</title></head><body><h1>{title}</h1>" );
        html.Append( Markup, $"<p>{Encode( report.RevisionName )} · {Encode( report.OriginalName )} · {Encode( report.Scope )}</p>" );
        html.Append( Markup, $"<p>{Encode( ErrorText.Format( FindingsText.ValidationReportSnapshot, report.ValidatedAtUtc, report.CapturedProjectVersion, report.AtExport.CurrentProjectVersion ) )}</p>" );
        html.Append( Markup, $"<p>{Encode( ErrorText.Format( FindingsText.ValidationReportSummary, report.Errors, report.Warnings ) )}</p>" );
        if ( report.AtExport.CommittedResultsStale )
        {
            html.Append( Markup, $"<p><strong>{Encode( FindingsText.ValidationReportStale )}</strong></p>" );
        }
        if ( report.AtExport.HasUnvalidatedDrafts )
        {
            html.Append( Markup, $"<p>{Encode( FindingsText.ValidationReportDrafts )}</p><ul>" );
            foreach ( var draft in report.AtExport.UnvalidatedDrafts )
            {
                html.Append( Markup, $"<li>{Encode( draft.Path )}</li>" );
            }
            html.Append( "</ul>" );
        }
        if ( report.Failure is { } failure )
        {
            html.Append( Markup, $"<p>{Encode( failure )}</p>" );
        }

        html.Append( Markup, $"<table><caption>{Encode( FindingsText.ValidationHtmlFindings )}</caption><thead><tr>" );
        foreach ( var heading in FindingsText.ValidationHtmlColumns.Split( '|' ) )
        {
            html.Append( Markup, $"<th scope=\"col\">{Encode( heading )}</th>" );
        }
        html.Append( "</tr></thead><tbody>" );
        foreach ( var finding in report.Findings )
        {
            html.Append( Markup,
                $"<tr><td>{Encode( finding.Severity )}</td><td>{Encode( finding.Rule )}</td><td>{Encode( finding.Location )}</td><td>{Encode( finding.Message )}</td><td>{Encode( finding.Detail )}</td></tr>" );
        }
        return html.Append( "</tbody></table></body></html>" ).ToString();
        static string Encode( string? value ) => WebUtility.HtmlEncode( value ?? "" );
    }
}
