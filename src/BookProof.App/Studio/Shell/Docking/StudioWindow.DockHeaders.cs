namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DockHost PanelHost => field ??= new( this );

    private DockTools<FloatingToolWindow> ToolsDocking => field ??= new( PanelHost, _names, Events, _navigation.Tabs, _document );

    private sealed class DockHost( StudioWindow window ) : IDockToolHost, IArrangementHost
    {
        public EditingSession Session => window.Session;

        public StudioRibbonTab RibbonTab => window.SelectedRibbonTab;

        public bool Closed => window._closed;

        public WorkspaceState State => window.State;

        public bool FileWriteInProgress => window.FileWriteInProgress;

        public void Arrange() => window.ApplyResponsiveWorkspace();

        public void MeasureLayout() => window.UpdateLayout();

        public void SetMode( WorkMode mode ) => window.SetWorkMode( mode );

        public void UpdatePdfControls() => window.UpdateLivePdfControls();

        public void ActivatePdf() => window.ActivatePdfSource();

        public void FocusCode() => window.FocusActiveCode();

        public void RestoreReading() => window.RestoreDockReading();

        public Task RefreshLayoutAsync()
        {
            window.Positions.FocusDocument = true;
            return window.RefreshAfterDraftEditAsync();
        }

        public void RestoreRibbon( StudioRibbonTab tab, bool collapsed )
        {
            window.SelectRibbonTab( tab );
            window.SetRibbonCollapsed( collapsed );
        }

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
