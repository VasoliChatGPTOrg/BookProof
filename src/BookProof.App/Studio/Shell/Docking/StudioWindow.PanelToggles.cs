using System.Globalization;
using Avalonia.Automation;
using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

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

    /// <summary>Ribbon commands that name a panel directly; each shares the panel's toggle.</summary>
    private static readonly ( string Command, string Pane )[] PanelCommandAliases = [ ( "panel-styles", "styles" ),
        ( "panel-history", "history" ),
        ( "panel-issues", "issues" ),
        ( "panel-dictionaries", "dictionaries" ),
        ( "panel-source", SourceToolPane ),
        ( "panel-bookmarks", "bookmarks" ) ,
        ( "panel-annotations", AnnotationsPane ),
        ( "panel-publication", PublicationPane ),
        ( "panel-automation", AutomationPane ) ];

    /// <summary>One icon per panel: it shows a hidden panel and hides a visible one, and its marked state follows the panel.</summary>
    private StackPanel PanelToggleControls()
    {
        Control[] toggles = [ .. ToggledPanels.Where( panel => panel.Pane is not ( BookPane or FindPane ) ).Select( Control ( panel ) => IconCommand( TogglePanelPrefix + panel.Pane, ToolTitle( panel.Pane ), panel.Icon ) ) ];
        // The toggles stand on the ribbon's two icon rows like the panel icons beside them.
        var upper = ( toggles.Length + 1 ) / 2;
        return Column( Row( toggles[ .. upper ] ), Row( toggles[ upper .. ] ) );
    }

    private void RegisterPanelToggleCommands()
    {
        _commandRouter.RegisterPrefix( TogglePanelPrefix, id => TogglePanelAsync( id[ TogglePanelPrefix.Length .. ] ), PanelToggleUnavailable );
        foreach ( var ( command, pane ) in PanelCommandAliases )
        {
            _commandRouter.Register( command, () => TogglePanelAsync( pane ), PanelToggleUnavailable );
        }
    }

    private string? PanelToggleUnavailable() => ToolDock is null ? UiText.WaitForTheCurrentToolOrDocumentOperation : null;

    private static IEnumerable<CommandDefinition> PanelAliasDefinitions() =>
        PanelCommandAliases.Select( alias => new CommandDefinition( alias.Command, ToolTitle( alias.Pane ), UiText.View ) );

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
            var action = UiText.Format( UiText.ToolPanelAction, visible ? UiText.Hide : UiText.Show, ToolTitle( pane ).ToLower( CultureInfo.CurrentUICulture ) );
            var aliases = PanelCommandAliases.Where( alias => alias.Pane == pane ).Select( alias => alias.Command ).Prepend( TogglePanelPrefix + pane );
            foreach ( var control in aliases.SelectMany( id => Commands.GetValueOrDefault( id ) ?? [] ) )
            {
                control.Classes.Set( StudioClasses.PanelShown, visible );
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
