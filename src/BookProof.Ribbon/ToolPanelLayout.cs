using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>One optional panel. Its ID is shared with the saved project and named workspace layouts.</summary>
public sealed record PanelDefinition( string Id, Func<string> Title );

/// <summary>A routed action placed below the panel's document controls. Omit the label to use the catalog title.</summary>
public sealed record PanelPlacement( string Pane, string Command, int Order, Func<string>? Label = null, string? Icon = null );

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
            if ( !slots.Contains( panel.Id ) || !_panels.TryAdd( panel.Id, panel ) )
            {
                throw new InvalidOperationException( invalid( panel.Id ) );
            }
        }

        Panes = [ .. WorkspaceDockingState.AdditionalPanes.Where( pane => Contains( pane.Id ) ) ];
        var seen = new HashSet<( string Pane, string Command )>();
        var installed = new List<PanelPlacement>();
        foreach ( var action in actions )
        {
            if ( !slots.Contains( action.Pane ) || string.IsNullOrWhiteSpace( action.Command ) || !seen.Add( ( action.Pane, action.Command ) ) )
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

    public string? Title( string id ) => _panels.GetValueOrDefault( id )?.Title();

    public IEnumerable<PanelPlacement> Actions( string id ) => _actions[ id ];
}
