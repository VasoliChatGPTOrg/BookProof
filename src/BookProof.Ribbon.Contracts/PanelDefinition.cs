namespace Vipl.BookProof.Ribbon;

/// <summary>One optional panel. Its ID is shared with the saved project and named workspace layouts.</summary>
public record PanelDefinition( string Id, Func<string> Title )
{
    public virtual bool HasView => false;

    /// <summary>New module panels declare a default region. Built-in slots keep their project defaults.</summary>
    public ToolDockRegion? DefaultRegion { get; init; }

    /// <summary>The layout metric with the height that the panel needs in the bottom region, when it needs more than the region starts with.</summary>
    public string? MinimumHeight { get; init; }
}

/// <summary>Each window supplies its own view context. The module owns controls and receives the latest workspace on refresh.</summary>
public sealed record PanelDefinition<TContext, TControl>( string Id, Func<string> Title, Func<TContext, PanelView<TControl>> Create )
    : PanelDefinition( Id, Title )
{
    public override bool HasView => true;
}

public sealed record PanelView<TControl>( TControl Content, Action<WorkspaceState>? OnRefresh = null )
{
    public void Refresh( WorkspaceState workspace ) => OnRefresh?.Invoke( workspace );
}

/// <summary>A routed action placed below the panel's document controls. Omit the label to use the catalog title.</summary>
public sealed record PanelPlacement( string Pane, string Command, int Order, Func<string>? Label = null, string? Icon = null );
