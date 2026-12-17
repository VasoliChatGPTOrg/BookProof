using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

public sealed class ToolPanelLayout
{
    private readonly Dictionary<string, PanelDefinition> _panels = new( StringComparer.Ordinal );
    private readonly ILookup<string, PanelPlacement> _actions;

    public ImmutableArray<( string Id, ToolDockRegion Region )> Panes { get; }

    public ToolPanelLayout( IEnumerable<PanelDefinition> panels, IEnumerable<PanelPlacement> actions, IReadOnlySet<string> commands, Func<string, string> invalid )
    {
        var slots = WorkspaceDockingState.AdditionalPanes.Select( pane => pane.Id ).ToHashSet( StringComparer.Ordinal );
        foreach ( var panel in panels )
        {
            var valid = panel.DefaultRegion is { } region
                ? WorkspaceDockingState.IsModulePane( panel.Id ) && Enum.IsDefined( region )
                : slots.Contains( panel.Id );
            if ( !valid || !_panels.TryAdd( panel.Id, panel ) )
            {
                throw new InvalidOperationException( invalid( panel.Id ) );
            }
        }

        var extensions = _panels.Values.Where( panel => panel.DefaultRegion.HasValue )
            .OrderBy( panel => panel.Id, StringComparer.Ordinal )
            .Select( panel => ( panel.Id, panel.DefaultRegion.GetValueOrDefault() ) );
        Panes = [ .. WorkspaceDockingState.AdditionalPanes.Where( pane => Contains( pane.Id ) ), .. extensions ];
        var seen = new HashSet<( string Pane, string Command )>();
        var installed = new List<PanelPlacement>();
        foreach ( var action in actions )
        {
            if ( ( !slots.Contains( action.Pane ) && !WorkspaceDockingState.IsModulePane( action.Pane ) ) || string.IsNullOrWhiteSpace( action.Command ) || !seen.Add( ( action.Pane, action.Command ) ) )
            {
                throw new InvalidOperationException( invalid( action.Pane ) );
            }
            if ( Contains( action.Pane ) && commands.Contains( action.Command ) )
            {
                installed.Add( action );
            }
        }
        _actions = installed.OrderBy( action => action.Order )
            .ThenBy( action => action.Command, StringComparer.Ordinal )
            .ToLookup( action => action.Pane, StringComparer.Ordinal );
    }

    public bool Contains( string id ) => _panels.ContainsKey( id );

    public PanelView<TControl>? CreateView<TContext, TControl>( string id, TContext context ) =>
        _panels.GetValueOrDefault( id ) is PanelDefinition<TContext, TControl> panel ? panel.Create( context ) : null;

    public string? Title( string id ) => _panels.GetValueOrDefault( id )?.Title();

    public IEnumerable<PanelPlacement> Actions( string id ) => _actions[ id ];
}
