using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Applies the current command state to the live placements of one workspace.</summary>
public sealed class CommandPlacements( CommandRouter router, IReadOnlyDictionary<string, List<Control>> placements, Func<string, string, bool, string> describeToggle )
{
    public void Attach( Action<string> execute )
    {
        foreach ( var ( id, controls ) in placements )
        {
            foreach ( var control in controls )
            {
                Attach( id, control, execute );
            }
        }
    }

    public static void Attach( string id, Control control, Action<string> execute )
    {
        switch ( control )
        {
            case Button button:
                button.Click += ( _, _ ) => execute( id );
                break;
            case MenuItem menu:
                menu.Click += ( _, _ ) => execute( id );
                break;
        }
    }

    /// <summary>Evaluate each action once for all of its current placements, including controls outside the ribbon.</summary>
    public void Refresh( IEnumerable<string> ids, Func<string, string>? help = null )
    {
        foreach ( var id in ids )
        {
            if ( !placements.TryGetValue( id, out var controls ) )
                continue;

            var reason = router.Unavailable( id );
            var tip = help is null ? null : reason ?? help( id );
            foreach ( var control in controls )
            {
                control.IsEnabled = reason is null;
                if ( tip is not null )
                {
                    ToolTip.SetTip( control, tip );
                }
            }
        }
    }

    public void ShowToggle( string id, bool? isChecked, string? tip = null )
    {
        foreach ( var control in placements.GetValueOrDefault( id ) ?? [] )
        {
            switch ( control )
            {
                case MenuItem item:
                    item.ToggleType = MenuItemToggleType.CheckBox;
                    item.IsChecked = isChecked == true;
                    break;
                case ToggleButton toggle:
                    toggle.IsChecked = isChecked;
                    break;
            }
            if ( tip is not null )
            {
                ToolTip.SetTip( control, tip );
            }
            else if ( control is ToggleButton && AutomationProperties.GetName( control ) is { Length: > 0 } name )
            {
                // A toggle without its own help says what it is, how to reach it and whether it is on.
                ToolTip.SetTip( control, describeToggle( id, name, isChecked == true ) );
            }
        }
    }
}
