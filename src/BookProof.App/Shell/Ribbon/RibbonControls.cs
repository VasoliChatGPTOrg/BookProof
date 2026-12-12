global using static Vipl.BookProof.App.Shell.Ribbon.RibbonControls;

namespace Vipl.BookProof.App.Shell.Ribbon;

internal static class RibbonControls
{
    internal static StackPanel Column( params Control[] controls )
    {
        var panel = new StackPanel
        {
            Classes = { StudioClasses.RibbonStack }
        };
        panel.Children.AddRange( controls );
        return panel;
    }

    internal static RibbonGroup Group( string caption, int priority, params Control[] controls )
    {
        var row = Row( controls );
        row.Classes.Add( StudioClasses.RibbonCommands );
        return new( caption, priority, row );
    }
}
