using Avalonia.Automation;
using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private EditingSession? _observedSession;
    private string? _saveFailure,_exportFailure;
    private bool _exportingRevision,_exportValidationBlocked;
    private bool FileWriteInProgress=>_savingProject||_exportingRevision||_exportingReport;
    internal Func<Book,string,IEnumerable<string?>,Task>? RevisionExportOverride;

    private void ObserveFileSession()
    {
        if(_observedSession!=null)_observedSession.Changed-=OnFileSessionChanged;
        _observedSession=Session;Session.Changed+=OnFileSessionChanged;
        _saveFailure=_exportFailure=null;_exportValidationBlocked=false;
        _validationReport=null;_reportFailure=null;
        _validatedRevision=_validatedOriginal=null;_validatedProfile=_validationFailure=null;_validatedVersion=-1;_validationIssues=[];
        CancelSourceNavigation();CancelFind();_findContext=null;_findSession=null;
        DisposeSynchronization();
        SetFindResults([],"Select a search target and enter text.");FindTask=Task.CompletedTask;
    }
    private void OnFileSessionChanged(object? sender,EventArgs args)
    {
        if(_closed)return;
        void Update(){CancelSynchronization();UpdateSelectedChangeDetails();UpdateComparisonFreshness();UpdateValidationStatus();UpdateFileCommands();QueuePositionStatus();if(ToolPaneSelected("find"))QueueFind(true);}
        if(Avalonia.Threading.Dispatcher.UIThread.CheckAccess())Update();
        else Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(!_closed)Update();});
    }

    private string? FileCommandUnavailable(string id)
    {
        if(FileWriteInProgress)return _savingProject?"Wait for the project save to finish.":_exportingRevision?"Wait for the EPUB export to finish.":"Wait for the report export to finish.";
        if(id=="export"&&Session.Project.After is not {IsEpub:true})return "Open a revision EPUB first.";
        if(id=="save"&&Session.Project.Before==null&&Session.Project.After==null&&Session.Project.PdfBytes==null)
            return "Open a book or source PDF before saving a project.";
        if(Session.Buffers.FirstOrDefault(b=>b.Modified&&b.Error!=null) is {} invalid)
            return "Fix or discard the invalid draft in "+invalid.Path+" before "+(id=="save"?"saving.":"exporting.");
        if(id=="export"&&!Session.HasDrafts&&_validationFailure!=null)return "Validation failed. Run Validation after correcting the profile/input: "+_validationFailure;
        if(id=="export"&&!Session.HasDrafts&&_exportValidationBlocked&&Session.Project.Profile.BlockExportOnErrors)
            return "Export blocked by validation errors. Open Validation to review the committed revision.";
        return null;
    }

    private void UpdateFileCommands()
    {
        if(Mockup||Session==null)return;
        if(ToolDock!=null)foreach(var id in ToolDock.PaneIds)if(ToolDock.FloatingWindow(id) is {} window)window.IsEnabled=!FileWriteInProgress;
        UpdateBookSourceHeaders();UpdateDocumentTabStates();UpdateZoomStatus();UpdateHistoryCommands();UpdateReportCommand();
        SaveLabel.Text=_savingProject?"Saving…":_saveFailure!=null?"Save failed":Session.Dirty||Session.HasDrafts?"● Unsaved":Session.Project.RequiresCompatibilityCopy&&_liveProjectPath==null?"Compatibility copy":"✓ Saved";
        SaveLabel.Classes.Set("studio-file-error",_saveFailure!=null);
        ToolTip.SetTip(SaveLabel,_saveFailure??(Session.Project.RequiresCompatibilityCopy?string.Join(" ",Session.Project.LoadWarnings):Session.Dirty||Session.HasDrafts?"The project has unsaved changes.":"The project has no pending content changes."));
        foreach(var id in new[]{"save","export"})
        {
            var reason=FileCommandUnavailable(id);var error=id=="save"?_saveFailure:_exportFailure;
            var busy=id=="save"?_savingProject:_exportingRevision;
            var label=busy?(id=="save"?"Saving…":"Exporting…"):error!=null?(id=="save"?"Retry save":"Retry export"):(id=="save"?"Save":"Export EPUB");
            var help=reason??(error!=null?"Last attempt failed: "+error+" Retry when ready.":id=="save"?(Session.Project.RequiresCompatibilityCopy?"Save a compatibility copy with a different filename. Original project settings are protected from overwrite.":"Save the portable project, applying valid drafts. Export is a separate action."):"Apply valid drafts, validate, and export a separate reviewed EPUB copy. This does not save the project.");
            foreach(var control in Commands.GetValueOrDefault(id)??[])
            {
                control.IsEnabled=reason==null;control.Classes.Set("studio-file-error",error!=null&&!busy);
                ToolTip.SetTip(control,help);AutomationProperties.SetHelpText(control,help);
                AutomationProperties.SetName(control,label+(id=="save"?" project":""));
                if(control is Button button)
                {
                    if(button.Content is TextBlock text)text.Text=label;
                    else if(button.Content is StackPanel row&&row.Children.OfType<TextBlock>().LastOrDefault() is {} caption)caption.Text=label;
                }
            }
        }
    }

    private (Control Control,bool Enabled)[] LockFileInputs()
    {
        CancelSynchronization();
        var inputs=new[]{DocumentHost,LeftHost,InspectorHost}.Select(c=>(Control:(Control)c,Enabled:c.IsEnabled)).ToArray();
        foreach(var input in inputs)input.Control.IsEnabled=false;
        UpdateFileCommands();return inputs;
    }
    private void RestoreFileInputs((Control Control,bool Enabled)[] inputs)
    {
        foreach(var input in inputs)input.Control.IsEnabled=input.Enabled;
        UpdateFileCommands();
        if(!_closed&&!State.PdfFocused&&(State.Editor is EditorView.Code or EditorView.Split)&&State.ActivePath is {} path&&CodeEditors.TryGetValue(State.ActiveSide+":"+path,out var editor))editor.TextArea.Focus();
        if(_closeAfterWrite&&!_closed){_closeAfterWrite=false;Avalonia.Threading.Dispatcher.UIThread.Post(Close);}
    }

    internal async Task ExportRevisionToAsync(string path)
    {
        if(FileWriteInProgress)throw new InvalidOperationException("Wait for the current file write before exporting.");
        _exportingRevision=true;_exportFailure=null;var inputs=LockFileInputs();
        try
        {
            var book=Session.Project.After??throw new InvalidOperationException("Open a revision EPUB first.");
            var protectedPaths=new[]{Session.Project.Before?.SourcePath,book.SourcePath,_livePdfSourcePath,_liveProjectPath,Session.Project.CompatibilitySourcePath};
            EpubExport.ValidateDestination(book,path,protectedPaths);
            await Session.ApplyDraftsAsync();book=Session.Project.After!;await RefreshLiveAsync();
            var issues=Inspector.Inspect(book,Session.Project.Profile);
            if(Session.Project.Before!=null)issues.AddRange(Inspector.CompareSemantics(Session.Project.Before,book));
            if(Session.Project.Profile.BlockExportOnErrors&&issues.Any(i=>i.Severity=="Error"))
                throw new InvalidOperationException("Export blocked: resolve validation errors or explicitly change the profile.");
            var version=Session.ChangeVersion;
            if(RevisionExportOverride!=null)await RevisionExportOverride(book,path,protectedPaths);
            else await EpubExport.WriteCopyAsync(book,path,protectedPaths);
            GlobalStatus.Text=version==Session.ChangeVersion?"Reviewed EPUB exported · project save is separate":"Reviewed EPUB snapshot exported; newer changes remain unsaved";
        }
        catch(Exception ex){_exportFailure=ex.Message;GlobalStatus.Text="EPUB export failed: "+ex.Message;throw;}
        finally {_exportingRevision=false;RestoreFileInputs(inputs);}
    }
}
