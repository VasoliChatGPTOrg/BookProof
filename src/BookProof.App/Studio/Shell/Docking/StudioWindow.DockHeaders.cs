namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DockHost PanelHost => field ??= new( this );

    private DockTools<FloatingToolWindow> ToolsDocking => field ??= new( PanelHost, _names, Events, _navigation.Tabs, _document );

    private sealed class DockHost( StudioWindow window ) : FeatureHost( window ), IDockToolHost, IArrangementHost
    {
        public StudioRibbonTab RibbonTab => Window.SelectedRibbonTab;

        public bool FileWriteInProgress => Window.FileWriteInProgress;

        public void Arrange() => Window.ApplyResponsiveWorkspace();

        public void MeasureLayout() => Window.UpdateLayout();

        public void SetMode( WorkMode mode ) => Window.SetWorkMode( mode );

        public void UpdatePdfControls() => Window.UpdateLivePdfControls();

        public void ActivatePdf() => Window.ActivatePdfSource();

        public void FocusCode() => Window.FocusActiveCode();

        public void RestoreReading() => Window.RestoreDockReading();

        public Task RefreshLayoutAsync()
        {
            Window.Positions.FocusDocument = true;
            return Window.RefreshAfterDraftEditAsync();
        }

        public void RestoreRibbon( StudioRibbonTab tab, bool collapsed )
        {
            Window.SelectRibbonTab( tab );
            Window.SetRibbonCollapsed( collapsed );
        }

        public string ToolTitle( string id ) => Window.ToolTitle( id );

        public void CaptureWorkspaceReading() => Window.CaptureWorkspaceReading();

        public async Task OpenComparisonAsync()
        {
            Window.SetWorkMode( WorkMode.Compare );
            await Window.RefreshAfterStructureChangeAsync();
        }

        public void ShowBottomTools() => Window.ShowBottomTools();

        public void RegionsChanged()
        {
            Window.ApplyResponsiveWorkspace();
            Window.CaptureToolDockState();
            if ( !Window._rendering.Suppressed && !Window._closed && Window.ToolPaneSelected( WorkspaceDockingState.FindPane ) )
            {
                Window.QueueFind();
            }
        }
    }
}
