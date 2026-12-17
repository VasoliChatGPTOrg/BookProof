using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>One optional panel. Its ID is shared with the saved project and named workspace layouts.</summary>
public sealed record PanelDefinition( string Id, Func<string> Title )
{
    /// <summary>New module panels declare a default region. Built-in slots keep their project defaults.</summary>
    public ToolDockRegion? DefaultRegion { get; init; }
}

/// <summary>A routed action placed below the panel's document controls. Omit the label to use the catalog title.</summary>
public sealed record PanelPlacement( string Pane, string Command, int Order, Func<string>? Label = null, string? Icon = null );
