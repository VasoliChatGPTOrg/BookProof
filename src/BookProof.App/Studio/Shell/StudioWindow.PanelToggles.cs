using Avalonia.Automation;
using static BookProof.Core.WorkspaceDockingState;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string TogglePanelPrefix = "toggle-panel:";

    /// <summary>The panels the View ribbon shows and hides, in ribbon order, with their icons.</summary>
    private static readonly ( string Pane, string Icon )[] ToggledPanels = [
        ( BookPane, "book" ),
        ( ChangesPane, "compare" ),
        ( InspectorPane, "inspector" ),
        ( ValidationPane, "validation" ),
        ( FindPane, "search" ),
        ( CorrectionPane, "edit" ),
        ( PdfAlignmentPane, "page-anchor" ) ];

    /// <summary>One icon per panel: it shows a hidden panel and hides a visible one, and its marked state follows the panel.</summary>
    private StackPanel PanelToggleControls() => Row( [ .. ToggledPanels.Where( panel => panel.Pane is not ( BookPane or FindPane ) ).Select( panel => ( Control ) IconCommand( TogglePanelPrefix + panel.Pane, ToolTitle( panel.Pane ), panel.Icon ) ) ] );

    private void RegisterPanelToggleCommands() => _commandRouter.RegisterPrefix( TogglePanelPrefix,
        id => TogglePanelAsync( id[ TogglePanelPrefix.Length .. ] ),
        () => ToolDock is null ? UiText.WaitForTheCurrentToolOrDocumentOperation : null );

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
            _ => BottomHost.IsVisible
        };
    }

    /// <summary>Hides a visible panel where it is docked or floats; shows any other panel through its focus command.</summary>
    private async Task TogglePanelAsync( string pane )
    {
        if ( !KnownPane( pane ) )
            return;
        if ( PanelVisible( pane ) )
        {
            await ChangeToolDockAsync( "hide", pane );
        }
        else
        {
            await FocusToolAsync( pane );
        }

        UpdatePanelToggles();
    }

    private void UpdatePanelToggles()
    {
        foreach ( var pane in ToggledPanels.Select( panel => panel.Pane ).Concat( AdditionalPanes.Select( panel => panel.Id ) ) )
        {
            var visible = PanelVisible( pane );
            var action = UiText.Format( UiText.ToolPanelAction, visible ? UiText.Hide : UiText.Show, ToolTitle( pane ).ToLower( System.Globalization.CultureInfo.CurrentUICulture ) );
            foreach ( var control in Commands.GetValueOrDefault( TogglePanelPrefix + pane ) ?? [] )
            {
                control.Classes.Set( "studio-panel-shown", visible );
                if ( control is MenuItem item )
                {
                    item.ToggleType = MenuItemToggleType.CheckBox;
                    item.IsChecked = visible;
                }
                AutomationProperties.SetName( control, action );
                ToolTip.SetTip( control, action );
            }
        }
    }
}
