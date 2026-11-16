using Avalonia.Threading;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _restoringDockLayout,_dockReadingScope,_dockPreviousRestoringLocations;
    private DispatcherTimer? _dockScreenTimer;
    private string? _dockScreenSignature;
    private void BeginDockReadingScope()
    {
        if(_dockReadingScope||_rendering||_restoringDockLayout||_restoringToolLayout||_closed)return;
        CaptureWorkspaceReading();_dockPreviousRestoringLocations=_restoringLocations;_restoringLocations=true;_dockReadingScope=true;
    }
    private void EndDockReadingScope()
    {
        if(!_dockReadingScope)return;
        try{UpdateDockRegions();RestoreWorkspaceReading();}
        finally{_restoringLocations=_dockPreviousRestoringLocations;_dockReadingScope=false;}
    }
    private void CaptureToolDockState()
    {if(ToolDock!=null&&!_restoringDockLayout&&!_restoringToolLayout)State.Docking=ToolDock.CaptureProjectState();}
    private void RestoreToolDockState(WorkspaceDockingState? saved)
    {
        if(ToolDock==null)return;_restoringDockLayout=true;
        try{ToolDock.RestoreProjectState(saved);}finally{_restoringDockLayout=false;}
        UpdateDockRegions();
    }
    private void RestoreDockReading()
    {
        var previous=_restoringLocations;_restoringLocations=true;
        try{RestoreWorkspaceReading();}finally{_restoringLocations=previous;}
    }
    private void StartDockScreenTracking()
    {
        _dockScreenTimer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
        _dockScreenTimer.Tick+=(_,_)=>
        {
            if(_closed||FileWriteInProgress||ToolDock==null)return;
            var signature=string.Join("|",Screens.All.Select(screen=>screen.WorkingArea.ToString()+":"+screen.Scaling));
            if(signature==_dockScreenSignature)return;_dockScreenSignature=signature;ToolDock.EnsureFloatingReachable();CaptureToolDockState();
        };
        _dockScreenTimer.Start();Closed+=(_,_)=>_dockScreenTimer.Stop();
    }
}
