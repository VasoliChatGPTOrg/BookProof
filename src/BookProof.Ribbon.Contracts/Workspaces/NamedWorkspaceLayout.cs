using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>
/// A workspace arrangement a person saved under a name: the kind of workspace it arranges and its panels, sizes and
/// source views. It holds no document content and is kept with the person's preferences, not with a project.
/// </summary>
public sealed class NamedWorkspaceLayout
{
    public string Name { get; init; } = "";
    public WorkspaceLayoutKind Kind { get; init; }
    public WorkspaceLayoutPreset Preset { get; init; } = new();
}
