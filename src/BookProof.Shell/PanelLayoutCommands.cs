using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

public sealed record PanelCommand( string Id, string TitleKey, string? Icon = null, ConsoleKey? Key = null, bool ExplorerOnly = false );

public sealed record PanelLayoutActions( Action<bool> CollapseRibbon, Action ApplyLayout, Action ShowDocking,
    Func<Task> HideInspector, Action BalanceColumns, Action FocusDivider, Action RefreshOutline, Action MaximizeEditor, Action<string> Notify );

/// <summary>Each group occupies its original palette slot. The host supplies only the live surface operations.</summary>
public sealed class PanelLayoutCommands( Func<ShellSession?> current, Func<bool> hasColumns, Func<string, string> text )
{
    private const string Dock = "tool-docking";
    private const string Hide = "hide-inspector";
    private const string Balance = "balance-source-columns";
    private const string Divider = "focus-source-divider";
    internal const string Refresh = "refresh-outline";
    private const string Maximize = "maximize-editor";
    private const string Automatic = "auto-panels";
    private const string Collapse = "collapse-ribbon";

    public static ImmutableArray<PanelCommand> Docking { get; } = [ new( Dock, "DockFloatPinOrHideWorkspaceTools", "dock" ) ];
    public static ImmutableArray<PanelCommand> Inspector { get; } = [ new( Hide, "HideInspector", "close" ) ];

    public static ImmutableArray<PanelCommand> Columns { get; } = [
        new( Balance, "BalanceSourceColumns", "split" ),
        new( Divider, "ResizeSourceColumnsWithKeyboard", "split" )
    ];

    public static ImmutableArray<PanelCommand> Editor { get; } = [ new( Maximize, "MaximizeEditor", "fit-width" ) ];
    public static ImmutableArray<PanelCommand> Outline { get; } = [ new( Refresh, "RefreshBookOutline", "structure", ConsoleKey.F5, ExplorerOnly: true ) ];
    public static ImmutableArray<PanelCommand> Panels { get; } = [ new( Automatic, "AutomaticPanelLayout", "panels" ) ];
    public static ImmutableArray<PanelCommand> Ribbon { get; } = [ new( Collapse, "CollapseOrExpandRibbon", "chevron-down", ConsoleKey.F1 ) ];

    public void Register<T>( CommandRegistry<T> router, PanelLayoutActions actions ) where T : ICommandDeclaration
    {
        router.Register( Dock, actions.ShowDocking, Unavailable );
        router.Register( Hide, actions.HideInspector, Unavailable );
        router.Register( Balance, actions.BalanceColumns, ColumnsUnavailable );
        router.Register( Divider, actions.FocusDivider, ColumnsUnavailable );
        router.Register( Refresh, () =>
        {
            actions.RefreshOutline();
            actions.Notify( text( "BookOutlineRefreshedFromCurrentDrafts" ) );
        }, Unavailable );
        router.Register( Maximize, actions.MaximizeEditor, Unavailable );
        router.Register( Automatic, () => Restore( actions ), Unavailable );
        router.Register( Collapse, () =>
        {
            if ( current()?.Editing is { } session )
            {
                actions.CollapseRibbon( !session.Workspace.RibbonCollapsed );
            }
        }, Unavailable );
    }

    private string? Unavailable() => current()?.Editing is null ? text( "WorkspaceNotIncluded" ) : null;

    private string? ColumnsUnavailable() => Unavailable() ?? ( hasColumns() ? null : text( "ShowAtLeastTwoSourceColumnsFirst" ) );

    private void Restore( PanelLayoutActions actions )
    {
        if ( current()?.Editing?.Workspace is not { } state )
            return;
        state.NavigatorPinned = false;
        state.InspectorPinned = false;
        state.InspectorHidden = false;
        actions.ApplyLayout();
        actions.Notify( text( "AutomaticPanelLayoutRestoredUsePanelsOrSearchCommands" ) );
    }
}
