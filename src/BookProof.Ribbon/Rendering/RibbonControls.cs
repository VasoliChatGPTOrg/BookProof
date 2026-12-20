using Avalonia.Controls;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Rendering;

public static class RibbonControls
{
    public static RibbonGroup Group( string caption, int priority, params Control[] controls )
    {
        var row = Row( controls );
        row.Classes.Add( StudioClasses.RibbonCommands );
        return new( caption, priority, row );
    }
}
