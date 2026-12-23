using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

public sealed class ToolPanelLayout
{
    private readonly Dictionary<string, PanelDefinition> _panels = new( StringComparer.Ordinal );
    private readonly Func<string, string> _invalid;
    private readonly ILookup<string, PanelPlacement> _actions;

    public ImmutableArray<( string Id, ToolDockRegion Region )> Panes { get; }

    public ToolPanelLayout( IEnumerable<PanelDefinition> panels, IEnumerable<PanelPlacement> actions, IReadOnlySet<string> commands, Func<string, string> invalid )
    {
        _invalid = invalid;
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

        var extensions = _panels.Values
            .Where( panel => panel.DefaultRegion.HasValue )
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

    private bool Contains( string id ) => _panels.ContainsKey( id );

    public PanelViews<TControl> Views<TControl>() => new( _panels, _invalid );

    public string? Title( string id ) => _panels.GetValueOrDefault( id )?.Title();

    public string? MinimumHeight( string id ) => _panels.GetValueOrDefault( id )?.MinimumHeight;

    public IEnumerable<PanelPlacement> Actions( string id ) => _actions[ id ];
}

/// <summary>Bind window services once. Only an installed panel being opened can construct its controls.</summary>
public sealed class PanelViews<TControl>
{
    private readonly IReadOnlyDictionary<string, PanelDefinition> _definitions;
    private readonly Func<string, string> _invalid;
    private readonly Dictionary<string, Func<PanelView<TControl>>> _factories = new( StringComparer.Ordinal );

    internal PanelViews( IReadOnlyDictionary<string, PanelDefinition> definitions, Func<string, string> invalid )
    {
        _definitions = definitions;
        _invalid = invalid;
    }

    public void Bind<TContext>( Func<TContext> context )
    {
        foreach ( var panel in _definitions.Values.OfType<PanelDefinition<TContext, TControl>>() )
        {
            if ( !_factories.TryAdd( panel.Id, () => panel.Create( context() ) ) )
            {
                throw new InvalidOperationException( _invalid( panel.Id ) );
            }
        }
    }

    public PanelView<TControl>? Create( string id )
    {
        if ( _factories.TryGetValue( id, out var create ) )
            return create();
        return _definitions.GetValueOrDefault( id ) is { HasView: true }
            ? throw new InvalidOperationException( _invalid( id ) )
            : null;
    }
}
