using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _exportingReport;
    private string? _reportFailure;
    internal Func<Task<string?>>? ReportPathOverride;
    internal Func<ValidationReportDocument,string,IEnumerable<string?>,Task>? ReportWriteOverride;
    private string? ReportUnavailable()=>FileWriteInProgress?"Wait for the current file write to finish.":_validationReport==null?"Open a revision and run Validation before exporting its report.":null;
    internal ValidationReportDocument CreateValidationReport()
    {
        if(_validationReport==null)throw new InvalidOperationException("No validation snapshot is available. Run Validation first.");
        var version=typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion??typeof(App).Assembly.GetName().Version?.ToString()??"unknown";
        return _validationReport.Export(version,Session.ChangeVersion,!ReferenceEquals(_validatedRevision,Session.Project.After)||!ReferenceEquals(_validatedOriginal,Session.Project.Before),_validatedProfile!=ValidationProfileKey(),Session.Buffers);
    }
    private async Task ExportValidationReportAsync()
    {
        if(ReportUnavailable() is {} reason){GlobalStatus.Text=reason;return;}
        var path=ReportPathOverride!=null?await ReportPathOverride():await SaveLivePathAsync("BookProof-validation.json","*.json");
        if(path!=null)await ExportValidationReportToAsync(path);
    }
    internal async Task ExportValidationReportToAsync(string path)
    {
        if(ReportUnavailable() is {} reason)throw new InvalidOperationException(reason);
        var report=CreateValidationReport();var inputs=new[]{Session.Project.Before?.SourcePath,Session.Project.After?.SourcePath,_livePdfSourcePath,_liveProjectPath,Session.Project.CompatibilitySourcePath};
        ValidationReportExport.ValidateDestination(path,inputs);
        _exportingReport=true;_reportFailure=null;var controls=LockFileInputs();
        try
        {
            if(ReportWriteOverride!=null)await ReportWriteOverride(report,path,inputs);else await ValidationReportExport.WriteAsync(report,path,inputs);
            GlobalStatus.Text=$"Validation JSON report exported · {report.Scope} · captured project version {report.CapturedProjectVersion}"+(report.AtExport.HasUnvalidatedDrafts?" · drafts excluded":"")+(report.AtExport.CommittedResultsStale?" · stale committed results identified":"");
        }
        catch(Exception ex){_reportFailure=ex.Message;GlobalStatus.Text="Report export failed: "+ex.Message;throw;}
        finally {_exportingReport=false;RestoreFileInputs(controls);}
    }
    private void UpdateReportCommand()
    {
        var reason=ReportUnavailable();var help=reason??(_reportFailure==null?"Export the captured validation snapshot as JSON; scope, version, locations, stale state and excluded drafts are explicit. This does not apply drafts or save the project.":"Report export failed: "+_reportFailure+" Retry when ready.");
        foreach(var control in Commands.GetValueOrDefault("report")??[])
        {
            control.IsEnabled=reason==null;control.Classes.Set("studio-file-error",_reportFailure!=null);ToolTip.SetTip(control,help);AutomationProperties.SetName(control,"Export validation JSON report");AutomationProperties.SetHelpText(control,help);
        }
    }
}
