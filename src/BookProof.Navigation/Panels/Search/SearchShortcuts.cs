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
        workspace.AddHandler( InputElement.KeyDownEvent, KeyDown, RoutingStrategies.Tunnel, true );
        workspace.AddHandler( InputElement.KeyUpEvent, KeyUp, RoutingStrategies.Tunnel, true );
        return;

        void KeyDown( object? sender, KeyEventArgs e )
        {
            doubleShift.KeyDown( e.Key );
            if ( shortcut( e ) == Commands )
            {
                Run( Commands, e );
            }
        }

        void KeyUp( object? sender, KeyEventArgs e )
        {
            if ( doubleShift.KeyUp( e.Key, TimeSpan.FromMilliseconds( Environment.TickCount64 ) ) )
            {
                Run( Everywhere, e );
            }
        }

        void Run( string command, KeyEventArgs e )
        {
            e.Handled = true;
            execute( command );
        }
    }
}
