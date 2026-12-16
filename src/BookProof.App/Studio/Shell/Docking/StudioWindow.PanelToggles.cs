using System.Globalization;
using Avalonia.Automation;
using Vipl.BookProof.Ribbon;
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

    private readonly HashSet<string> _absentPanelCommands;

    private static IEnumerable<string> ToggleCommands( string pane ) =>
        PanelCommandAliases.Where( alias => alias.Pane == pane )
            .Select( alias => alias.Command )
            .Prepend( TogglePanelPrefix + pane );

    /// <summary>Apply the edition's fixed omissions to every placement, including controls created after startup.</summary>
    private static HashSet<string> AbsentPanelCommands( ToolPanelLayout panels )
    {
        var commands = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var ( pane, _ ) in AdditionalPanes.Where( pane => !panels.Contains( pane.Id ) ) )
        {
            commands.UnionWith( ToggleCommands( pane ) );
            switch ( pane )
            {
                case NotesPane:
                    commands.Add( "show-notes" );
                    break;
                case "issues":
                    commands.Add( "layout-proofreading" );
                    break;
            }
        }
        return commands;
    }

    private void RegisterPanelToggleCommands()
    {
        foreach ( var ( pane, _ ) in WorkspaceDockingState.Defaults )
        {
            RegisterToggle( TogglePanelPrefix + pane, pane );
        }
        foreach ( var ( command, pane ) in PanelCommandAliases )
        {
            RegisterToggle( command, pane );
        }
        return;

        void RegisterToggle( string command, string pane ) =>
            _commandRouter.Register( command, () => TogglePanelAsync( pane ), () => PanelUnavailable( pane ) );
    }

    private string? PanelUnavailable( string pane )
    {
        if ( ToolDock is null )
            return UiText.WaitForTheCurrentToolOrDocumentOperation;
        return ToolDock.PaneIds.Contains( pane ) ? null : UiText.PanelNotInstalled;
    }

    private IEnumerable<CommandDefinition> PanelAliasDefinitions() =>
        PanelCommandAliases.Where( alias => _runtime.Panels.Contains( alias.Pane ) ).Select( alias => new CommandDefinition( alias.Command, ToolTitle( alias.Pane ), UiText.View ) );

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
        if ( ToolDock?.PaneIds.Contains( pane ) != true )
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
        foreach ( var pane in ToggledPanels.Select( panel => panel.Pane ).Concat( _runtime.Panels.Panes.Select( panel => panel.Id ) ) )
        {
            var visible = PanelVisible( pane );
            var action = UiText.Format( UiText.ToolPanelAction, visible ? ShellText.Hide : ShellText.Show, ToolTitle( pane ).ToLower( CultureInfo.CurrentUICulture ) );
            foreach ( var control in ToggleCommands( pane ).SelectMany( id => Commands.GetValueOrDefault( id ) ?? [] ) )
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
