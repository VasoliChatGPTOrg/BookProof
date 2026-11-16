using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal async Task LoadProjectLiveAsync(string path,bool confirmReplacement=false)
    {
        if(FileWriteInProgress)throw new InvalidOperationException("Wait for the file write before opening another project.");
        var currentSession=Session;var project=await ReviewProject.LoadAsync(path);
        if(project.PdfBytes is {} bytes)
        {
            if(bytes.LongLength>768L*1024*1024)throw new InvalidDataException("PDF exceeds the 768 MiB limit.");
            var count=await Task.Run(()=>PDFtoImage.Conversion.GetPageCount(new MemoryStream(bytes)));
            if(count<1)throw new InvalidDataException("PDF has no readable pages.");
        }
        if(!ReplacementSessionCurrent(currentSession)||confirmReplacement&&!await ConfirmLiveReplacementAsync()||!ReplacementSessionCurrent(currentSession))return;
        CleanupLiveViews();_bookRevealReads.Clear();ClearLivePdfData();StyleSelection=null;_livePdfSourcePath=null;
        var savedTools=project.Workspace.ToolLayout;var savedDocking=project.Workspace.Docking;
        _restoringToolLayout=true;
        try
        {
            State=project.Workspace;Session=new EditingSession(project);_liveProjectPath=project.RequiresCompatibilityCopy?null:path;
            ObserveFileSession();
            _liveChange=null;_liveComparison=null;
            var ribbon=State.RibbonTab;var collapsed=State.RibbonCollapsed;var pdfFocus=State.PdfFocused;var follow=State.FollowPdf;
            State.FollowPdf=false;
            SetWorkMode(State.Mode);RestoreToolDockState(savedDocking);
            if(project.PdfBytes!=null)await LoadLivePdfAsync(project.PdfBytes,project.PdfName??"source.pdf",preserveMapping:true,markDirty:false);
            else await RefreshLiveAsync();
            State.FollowPdf=follow;UpdateLivePdfControls();State.PdfFocused=pdfFocus;
            if(pdfFocus)ActivatePdfSource();
            Ribbon.SelectedIndex=ribbon;SetRibbonCollapsed(collapsed);
            ApplyToolLayout(savedTools);ToolDock?.RestoreProjectSelections(savedDocking);RestoreDockReading();
            if(!pdfFocus&&State.ActivePath is {} active&&CodeEditors.TryGetValue(State.ActiveSide+":"+active,out var editor)){Activate();editor.TextArea.Focus();}
            Session.MarkSaved();UpdateFileCommands();
            if(project.LoadWarnings.Count>0)GlobalStatus.Text=string.Join(" ",project.LoadWarnings);
        }
        finally{_restoringToolLayout=false;}
    }
}
