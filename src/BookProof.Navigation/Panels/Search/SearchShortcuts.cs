using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.Navigation;

/// <summary>The keys that open the search palette from anywhere in a workspace: the command-search shortcuts and two Shift taps.</summary>
public static class SearchShortcuts
{
    public const string Commands = "command-search", Everywhere = "search-everywhere";

    public static void Attach( InputElement workspace, TimeSpan doubleShiftInterval, Func<KeyEventArgs, string?> shortcut, Action<string> execute )
    {
        DoubleShiftGesture doubleShift = new( doubleShiftInterval );
        workspace.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) =>
        {
            doubleShift.KeyDown( e.Key );
            if ( shortcut( e ) == Commands )
            {
                e.Handled = true;
                execute( Commands );
            }
        },
            RoutingStrategies.Tunnel,
            true );
        workspace.AddHandler( InputElement.KeyUpEvent,
            ( _, e ) =>
        {
            if ( doubleShift.KeyUp( e.Key, TimeSpan.FromMilliseconds( Environment.TickCount64 ) ) )
            {
                e.Handled = true;
                execute( Everywhere );
            }
        },
            RoutingStrategies.Tunnel,
            true );
    }
}
