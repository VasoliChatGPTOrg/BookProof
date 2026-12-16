using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings;

/// <summary>Reports describe one validation snapshot. The destination picker can outlive its book or check.</summary>
public sealed class ValidationReports( ReviewAnalysis analysis, Func<EditingSession?> current )
{
    public ValidationReportDocument Create( EditingSession session, string version )
    {
        var report = analysis.Validation.Report ?? throw new BookOperationRefusedException( FindingsText.NoValidationSnapshotIsAvailableRunValidationFirst );
        var state = analysis.StateFor( session );
        return report.Export( version, session.ChangeVersion, state.ContentChanged, state.ProfileChanged, session.Buffers );
    }

    public async Task ChooseAsync( string id, Func<string, Task<string?>> choose, Func<string, Task> write, Action<string> status )
    {
        if ( current() is not { } session )
            return;
        var ( original, revision ) = ( session.Project.Before, session.Project.After );
        var report = analysis.Validation.Report;
        var extension = id switch
        {
            ValidationReportCommands.Html => ValidationReportExport.HtmlExtension,
            ValidationReportCommands.Text => ValidationReportExport.TextExtension,
            _ => ValidationReportExport.FileExtension
        };
        var path = await choose( extension );
        if ( path is null || current() is not { } active )
            return;
        if ( !ReferenceEquals( session, active ) || !ReferenceEquals( original, session.Project.Before ) ||
            !ReferenceEquals( revision, session.Project.After ) || !ReferenceEquals( report, analysis.Validation.Report ) )
        {
            status( FindingsText.ValidationReportSourceChanged );
            return;
        }
        await write( path );
    }

    public static string Confirmation( string path, ValidationReportDocument report ) => Path.GetExtension( path ).ToLowerInvariant() switch
    {
        ValidationReportExport.HtmlExtension => FindingsText.ValidationHtmlReportExported,
        ValidationReportExport.TextExtension => FindingsText.ValidationTextReportExported,
        _ => ControlsText.Format( FindingsText.ValidationJSONReportExportedCapturedProjectVersion, report.Scope, report.CapturedProjectVersion,
            report.AtExport.HasUnvalidatedDrafts ? FindingsText.ReportExcludedDraftsSuffix : "",
            report.AtExport.CommittedResultsStale ? FindingsText.ReportStaleResultsSuffix : "" )
    };
}
