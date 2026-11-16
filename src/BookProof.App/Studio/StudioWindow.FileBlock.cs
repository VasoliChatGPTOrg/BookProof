using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _openingFileBlock;
    internal Task FileBlockNavigationTask {get;private set;}=Task.CompletedTask;
    private string? BlockingFileIssue()=>Session.Buffers.Any(buffer=>buffer.Modified&&buffer.Diagnostic!=null)?FileCommandUnavailable("save"):
        Session.Project.After!=null&&!Session.HasDrafts&&(_validationFailure!=null||_exportValidationBlocked&&Session.Project.Profile.BlockExportOnErrors)?FileCommandUnavailable("export"):null;
    private Task ShowFileBlockAsync(string reason)=>FileBlockNavigationTask=ShowFileBlockCoreAsync(reason);
    private async Task ShowFileBlockCoreAsync(string reason)
    {
        GlobalStatus.Text=reason;
        if(_openingFileBlock||_executing||_closed||FileWriteInProgress)return;
        _openingFileBlock=true;var session=Session;
        try
        {
            var invalid=Session.Buffers.FirstOrDefault(buffer=>buffer.Modified&&buffer.Diagnostic!=null);
            await FocusToolAsync("focus-validation");
            if(invalid?.Diagnostic is {} diagnostic)
            {
                var source=invalid.Draft;
                DiagnosticNavigationTask=NavigateSourceDiagnosticAsync(new(invalid,source,diagnostic,true));await DiagnosticNavigationTask;
                if(ReferenceEquals(session,Session)&&invalid.Draft==source&&invalid.Diagnostic==diagnostic)
                    GlobalStatus.Text=reason+" "+GlobalStatus.Text+". No files were written; all drafts remain pending.";
                else GlobalStatus.Text="The draft changed while opening its error. Retry Save or Export with the current source.";
            }
            else if((_validationIssues.FirstOrDefault(row=>row.Severity=="Error"&&row.Source!=null)??_validationIssues.FirstOrDefault(row=>row.Severity=="Error")) is {} problem)
            {
                this.FindControl<ComboBox>("StudioProblemFilter")!.SelectedIndex=1;
                this.FindControl<ListBox>("StudioProblems")!.SelectedItem=problem;
                if(problem.Source!=null)
                {ProblemNavigationTask=NavigateProblemAsync(problem);await ProblemNavigationTask;GlobalStatus.Text=reason+" "+GlobalStatus.Text+". No files were written.";}
                else GlobalStatus.Text=reason+" Review the selected book-wide validation problem. No files were written.";
            }
            else GlobalStatus.Text=reason;
        }
        catch(Exception ex){GlobalStatus.Text=reason+" Could not open the blocking error: "+ex.Message;}
        finally{_openingFileBlock=false;}
    }
}
