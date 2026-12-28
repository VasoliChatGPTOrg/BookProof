namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly PanelToggles _panelToggles;

    /// <summary>One icon per panel: it shows a hidden panel and hides a visible one, and its marked state follows the panel.</summary>
    private StackPanel PanelToggleControls()
    {
        var toggles = PanelToggles.Buttons( ToolTitle, ( id, label, icon ) => IconCommand( id, label, icon ) );
        // The toggles stand on the ribbon's two icon rows like the panel icons beside them.
        var upper = ( toggles.Length + 1 ) / 2;
        return Column( Row( toggles[ .. upper ] ), Row( toggles[ upper .. ] ) );
    }

    private string? PanelUnavailable( string pane )
    {
        if ( ToolDock is null )
            return UiText.WaitForTheCurrentToolOrDocumentOperation;
        return ToolDock.PaneIds.Contains( pane ) ? null : UiText.PanelNotInstalled;
    }

    /// <summary>
    /// A panel is visible while its tab is selected in a shown dock region or its floating window is open. A panel that is
    /// docked behind another tab or in a collapsed region counts as hidden, so its toggle brings it forward.
    /// </summary>
    private bool PanelVisible( string pane )
    {
        if ( ToolDock is null || !ToolDock.PaneIds.Contains( pane ) || ToolDock.IsHidden( pane ) || !ToolDock.IsSelected( pane ) )
            return false;
        if ( ToolDock.IsFloating( pane ) )
            return true;
        return ToolDock.RegionFor( pane ) switch
        {
            DockRegion.Left => LeftHost.IsVisible,
            DockRegion.Right => InspectorHost.IsVisible,
            _ => _panels.BottomShown
        };
    }

    /// <summary>Hides a visible panel where it is docked or floats; shows any other panel through its focus command.</summary>
    private async Task TogglePanelAsync( string pane )
    {
        if ( ToolDock?.PaneIds.Contains( pane ) != true )
            return;
        if ( PanelVisible( pane ) )
        {
            await ChangeToolDockAsync( "hide", pane );
        }
        else if ( pane == WorkspaceDockingState.BookPane )
        {
            await ShowBookContentsAsync();
        }
        else
        {
            await FocusToolAsync( pane );
        }

        UpdatePanelToggles();
    }

    private void UpdatePanelToggles() => _panelToggles.Update( PanelVisible, ToolTitle, Commands );
}
