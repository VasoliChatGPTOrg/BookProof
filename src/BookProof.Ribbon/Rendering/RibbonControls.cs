using Avalonia.Controls;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

public static class RibbonControls
{
    public static RibbonGroup Group( string caption, int priority, params Control[] controls ) => Group( caption, priority, RibbonGroup.UnnamedIcon, controls );

    /// <summary>A group whose <paramref name="icon" /> stands for it while it is folded.</summary>
    public static RibbonGroup Group( string caption, int priority, string icon, params Control[] controls )
    {
        var row = Row( controls );
        row.Classes.Add( StudioClasses.RibbonCommands );
        return new( caption, priority, row, icon );
    }
}
