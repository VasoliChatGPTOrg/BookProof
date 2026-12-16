namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DockTools<FloatingToolWindow> ToolsDocking => field ??= new( new DockHost( this ), _names, Events, _navigation.Tabs, _document );

    private sealed class DockHost( StudioWindow window ) : IDockToolHost
    {
        public WorkspaceState State => window.State;
        public bool FileWriteInProgress => window.FileWriteInProgress;

        public void Track( string id, Control control ) => window.Track( id, control );

        public Task ExecuteAsync( string id ) => window.ExecuteAsync( id );

        public string ToolTitle( string id ) => window.ToolTitle( id );

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public void CaptureWorkspaceReading() => window.CaptureWorkspaceReading();

        public async Task OpenComparisonAsync()
        {
            window.SetWorkMode( WorkMode.Compare );
            await window.RefreshAfterStructureChangeAsync();
        }

        public void ShowBottomTools() => window.ShowBottomTools();

        public void RegionsChanged()
        {
            window.ApplyResponsiveWorkspace();
            window.CaptureToolDockState();
            if ( !window._rendering.Suppressed && !window._closed && window.ToolPaneSelected( WorkspaceDockingState.FindPane ) )
            {
                window.QueueFind();
            }
        }
    }
}
