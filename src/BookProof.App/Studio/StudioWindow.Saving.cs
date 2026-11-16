using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _savingProject,_closed,_closeAfterWrite;
    private Task? _projectSaveTask;
    internal Func<ReviewProject,string,Task>? ProjectSaveOverride;

    internal async Task SaveProjectToAsync(string path)
    {
        if(_savingProject){if(_projectSaveTask!=null)await _projectSaveTask;return;}
        if(_exportingRevision)throw new InvalidOperationException("Wait for the EPUB export before saving a project.");
        if(_exportingReport)throw new InvalidOperationException("Wait for the report export before saving a project.");
        Session.Project.ValidateSaveDestination(path);
        CaptureWorkspaceReading();
        _savingProject=true;_saveFailure=null;
        var session=Session;
        var inputs=LockFileInputs();
        try
        {
            _projectSaveTask=WriteAsync();await _projectSaveTask;
        }
        catch(Exception ex)
        {
            if(!_closed)
            {
                _saveFailure=ex.Message;await RefreshLiveAsync();
                GlobalStatus.Text="Project save failed: "+ex.Message;
            }
            throw;
        }
        finally
        {
            _savingProject=false;_projectSaveTask=null;
            RestoreFileInputs(inputs);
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
