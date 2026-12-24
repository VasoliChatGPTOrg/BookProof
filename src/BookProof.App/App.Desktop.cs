using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App;

/// <summary>The desktop host: the workspace is the main native window of the classic desktop lifetime.</summary>
public partial class App
{
    /// <summary>The control in a floating window that takes the keyboard back once the window with this property has it again after a dialog.</summary>
    private static readonly AttachedProperty<Control?> KeyboardReturnProperty = AvaloniaProperty.RegisterAttached<App, Window, Control?>( "KeyboardReturn" );

    static App()
    {
        InputElement.KeyDownEvent.AddClassHandler<Window>( KeepKeyboard, RoutingStrategies.Tunnel );
        InputElement.PointerPressedEvent.AddClassHandler<Window>( KeepKeyboard, RoutingStrategies.Tunnel );
        return;

        // The reader already works in the window itself.
        static void KeepKeyboard( Window window, RoutedEventArgs e ) => window.ClearValue( KeyboardReturnProperty );
    }

    /// <summary>Whether the workspace draws its own title bar and window buttons; macOS keeps its native ones.</summary>
    internal static bool DrawsWindowChrome => !OperatingSystem.IsMacOS();

    private void ShowMainWindow()
    {
        if ( ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop )
        {
            desktop.MainWindow = PlaceMainWindow( CreateMainWindow( desktop.Args ?? [] ) );
        }
    }

    /// <summary>Centers the main window on its screen, whole.</summary>
    internal static Window PlaceMainWindow( Window window )
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        KeepOnScreen( window, window );
        // #675. AppKit reports the native frame only after Show. Include its title bar once Avalonia has measured it.
        if ( OperatingSystem.IsMacOS() )
        {
            window.Opened += ( _, _ ) => KeepOnScreen( window, window );
        }
        return window;
    }

    /// <summary>
    /// Limits a window that is about to be shown to the work area of the screen on which its owner stands. A laptop or an enlarged desktop can
    /// have less room than the window asks for, and its status bar or its buttons would stand behind the taskbar (#63).
    /// </summary>
    internal static void KeepOnScreen( Window window, Window owner )
    {
        if ( ( window.Screens.ScreenFromWindow( owner ) ?? window.Screens.Primary ) is not { } screen )
            return;
        window.ApplyStyling();
        var frame = ( window.FrameSize is { } outer ? outer - window.ClientSize : default ) + DrawnFrame( window );
        var room = screen.WorkingArea.Size.ToSize( screen.Scaling ) - frame;
        window.MinWidth = Math.Min( window.MinWidth, room.Width );
        window.MinHeight = Math.Min( window.MinHeight, room.Height );
        window.Width = Math.Min( window.Width, room.Width );
        window.Height = Math.Min( window.Height, room.Height );
        if ( window.SizeToContent.HasFlag( SizeToContent.Height ) )
        {
            window.MaxHeight = Math.Min( window.MaxHeight, room.Height );
        }
    }

    /// <summary>
    /// The edge and the shadow that Avalonia draws around the main window where the system draws no frame. The window of the system is larger by
    /// them than the size that is asked for.
    /// </summary>
    private static Size DrawnFrame( Window window )
    {
        if ( window.IsExtendedIntoWindowDecorations || window.GetVisualParent()?.GetLogicalChildren().OfType<WindowDrawnDecorations>().FirstOrDefault() is not { } drawn )
            return default;
        return default( Size ).Inflate( ( drawn.HasBorder ? drawn.FrameThickness : default ) + ( drawn.HasShadow ? drawn.ShadowThickness : default ) );
    }

    /// <summary>The dialog that waits for an answer above a window. The system blocks the window itself meanwhile, but no other one of the workspace.</summary>
    internal static Window? DialogAbove( Window owner ) =>
        owner.OwnedWindows.FirstOrDefault( window => window.IsDialog ) is { } dialog ? DialogAbove( dialog ) ?? dialog : null;

    /// <summary>The control that has the keyboard in a floating window, or gets it back there from a dialog that has just closed.</summary>
    internal static Control? KeyboardBeside( Window owner ) =>
        owner.OwnedWindows.FirstOrDefault( window => window.IsKeyboardFocusWithin )?.FocusManager.GetFocusedElement() as Control ??
        owner.GetValue( KeyboardReturnProperty );

    /// <summary>
    /// Asks with a dialog, which gives the keyboard to <paramref name="owner"/> as it closes. The floating window that had it before takes it
    /// back, unless the command that asked has moved it within the owner by then (#63). A dialog of the system belongs to the window that
    /// <paramref name="ask"/> receives, the one in which the reader works, because a window manager gives the keyboard to no other after it.
    /// </summary>
    internal static async Task<T> AskAsync<T>( Window owner, Func<TopLevel, Task<T>> ask )
    {
        var control = KeyboardBeside( owner );
        owner.ClearValue( KeyboardReturnProperty );
        if ( control is null || TopLevel.GetTopLevel( control ) is not Window before )
            return await ask( owner );
        var answer = await ask( before );
        // #675. A native sheet can reactivate the floating window before the answer reaches us.
        if ( before.IsActive )
        {
            ReturnKeyboard( control );
            return answer;
        }
        owner.SetValue( KeyboardReturnProperty, control );
        owner.Activated += Return;
        before.Activated += Return;
        if ( owner.IsActive )
        {
            before.Activate();
        }

        return answer;

        // One system activates the owner before the answer arrives, another only once the command has gone on with it, perhaps to the next question.
        void Return( object? sender, EventArgs e )
        {
            var returning = ReferenceEquals( owner.GetValue( KeyboardReturnProperty ), control );
            if ( returning && ReferenceEquals( sender, owner ) && !owner.IsKeyboardFocusWithin )
            {
                before.Activate();
                return;
            }

            owner.Activated -= Return;
            before.Activated -= Return;
            if ( returning )
            {
                owner.ClearValue( KeyboardReturnProperty );
                if ( ReferenceEquals( sender, before ) )
                {
                    ReturnKeyboard( control );
                }
            }
        }
    }

    /// <summary>Gives the keyboard to a control that lost it while its floating window waited, if that window is still the active one.</summary>
    internal static void ReturnKeyboard( Control control )
    {
        if ( TopLevel.GetTopLevel( control ) is Window { IsActive: true } )
        {
            control.Focus();
        }
    }

    /// <summary>
    /// A floating window that closes while the reader works in the application leaves the keyboard to its owner (#63). A window manager may be giving
    /// it to the floating window at that moment, and no window would have it then.
    /// </summary>
    internal static void LeaveKeyboardToOwner( Window floating, Window owner )
    {
        var working = false;
        floating.Closing += ( _, _ ) => working = floating.IsActive || owner.IsActive;
        floating.Closed += ( _, _ ) =>
        {
            if ( working )
            {
                owner.Activate();
            }
        };
    }

    /// <summary>Makes a successor workspace the application's main window when it replaces the current one.</summary>
    internal static void ReplaceMainWindow( Window current, Window successor )
    {
        if ( Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && ReferenceEquals( desktop.MainWindow, current ) )
        {
            desktop.MainWindow = successor;
        }
    }
}
