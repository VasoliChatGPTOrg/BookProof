using System.Globalization;
using System.Net;
using System.Text;

namespace Vipl.BookProof.Core;

internal static class ValidationReportHtml
{
    internal static string Render( ValidationReportDocument report )
    {
        static string Encode( string? value ) => WebUtility.HtmlEncode( value ?? "" );
        var title = Encode( ErrorText.ValidationReportTitle );
        var html = new StringBuilder();
        html.Append( $"<!doctype html><html lang=\"{Encode( CultureInfo.CurrentUICulture.Name )}\"><head><meta charset=\"utf-8\"><title>{title}</title></head><body><h1>{title}</h1>" );
        html.Append( $"<p>{Encode( report.RevisionName )} · {Encode( report.OriginalName )} · {Encode( report.Scope )}</p>" );
        html.Append( $"<p>{Encode( ErrorText.Format( ErrorText.ValidationReportSnapshot, report.ValidatedAtUtc, report.CapturedProjectVersion, report.AtExport.CurrentProjectVersion ) )}</p>" );
        html.Append( $"<p>{Encode( ErrorText.Format( ErrorText.ValidationReportSummary, report.Errors, report.Warnings ) )}</p>" );
        if ( report.AtExport.CommittedResultsStale )
        {
            html.Append( $"<p><strong>{Encode( ErrorText.ValidationReportStale )}</strong></p>" );
        }
        if ( report.AtExport.HasUnvalidatedDrafts )
        {
            html.Append( $"<p>{Encode( ErrorText.ValidationReportDrafts )}</p><ul>" );
            foreach ( var draft in report.AtExport.UnvalidatedDrafts )
            {
                html.Append( $"<li>{Encode( draft.Path )}</li>" );
            }
            html.Append( "</ul>" );
        }
        if ( report.Failure is { } failure )
        {
            html.Append( $"<p>{Encode( failure )}</p>" );
        }

        html.Append( $"<table><caption>{Encode( ErrorText.ValidationHtmlFindings )}</caption><thead><tr>" );
        foreach ( var heading in ErrorText.ValidationHtmlColumns.Split( '|' ) )
        {
            html.Append( $"<th scope=\"col\">{Encode( heading )}</th>" );
        }
        html.Append( "</tr></thead><tbody>" );
        foreach ( var finding in report.Findings )
        {
            html.Append( $"<tr><td>{Encode( finding.Severity )}</td><td>{Encode( finding.Rule )}</td><td>{Encode( finding.Location )}</td><td>{Encode( finding.Message )}</td><td>{Encode( finding.Detail )}</td></tr>" );
        }
        return html.Append( "</tbody></table></body></html>" ).ToString();
    }
}
