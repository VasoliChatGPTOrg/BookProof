using System.Collections.Immutable;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>One dock operation. The palette, docking menu and router share its complete command ID.</summary>
public sealed record DockAction( string Id, string Label, string Icon )
{
    public string Command( string pane ) => $"tool:{Id}:{pane}";

    public string Caption( bool pinned ) => Id == "pin" && pinned ? ShellText.Unpin : Label;

    public static ImmutableArray<DockAction> All => [
        new( "show", ShellText.Show, "panels" ),
        new( "left", ShellText.DockLeft, "dock" ),
        new( "right", ShellText.DockRight, "dock" ),
        new( "bottom", ShellText.DockBottom, "dock" ),
        new( "float", ShellText.Float, "float" ),
        new( "pin", ShellText.Pin, "pin" ),
        new( "hide", ShellText.Hide, "close" ) ];
}
