using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _savingProject,_closed,_closeAfterSave;
    private Task? _projectSaveTask;
    internal Func<ReviewProject,string,Task>? ProjectSaveOverride;

    internal async Task SaveProjectToAsync(string path)
    {
        if(_savingProject){if(_projectSaveTask!=null)await _projectSaveTask;return;}
        _savingProject=true;
        var session=Session;
        var inputs=new[]{DocumentHost,LeftHost,InspectorHost}.Select(c=>(Control:(Control)c,Enabled:c.IsEnabled))
            .Concat(new[]{"save","export"}.SelectMany(id=>Commands.GetValueOrDefault(id)??[]).Select(c=>(Control:c,Enabled:c.IsEnabled))).ToArray();
        foreach(var input in inputs)input.Control.IsEnabled=false;
        SaveLabel.Text="Saving…";
        try
        {
            _projectSaveTask=WriteAsync();await _projectSaveTask;
        }
        catch(Exception ex)
        {
            if(!_closed)
            {
                await RefreshLiveAsync();SaveLabel.Text="Save failed";
                GlobalStatus.Text="Project save failed: "+ex.Message;
            }
            throw;
        }
        finally
        {
            foreach(var input in inputs)input.Control.IsEnabled=input.Enabled;
            _savingProject=false;_projectSaveTask=null;
            if(!_closed&&State.Editor==EditorView.Code&&!State.PdfFocused&&State.ActivePath is {} active&&CodeEditors.TryGetValue(State.ActiveSide+":"+active,out var editor))editor.TextArea.Focus();
            if(_closeAfterSave&&!_closed){_closeAfterSave=false;Avalonia.Threading.Dispatcher.UIThread.Post(Close);}
        }
        async Task WriteAsync()
        {
            await session.ApplyDraftsAsync();var version=session.ChangeVersion;
            if(ProjectSaveOverride!=null)await ProjectSaveOverride(session.Project,path);
            else await session.Project.SaveAsync(path);
            var current=ReferenceEquals(Session,session)&&session.MarkSaved(version);
            if(ReferenceEquals(Session,session))_liveProjectPath=path;
            if(_closed)return;
            await RefreshLiveAsync();
            SaveLabel.Text=current?"✓ Saved":"● Unsaved";
            GlobalStatus.Text=current?"Project saved":"Project snapshot saved; newer changes remain unsaved";
        }
    }
}
