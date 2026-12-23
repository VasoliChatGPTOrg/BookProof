using Avalonia.Controls.ApplicationLifetimes;

namespace Vipl.BookProof.App;

/// <summary>The desktop host: the workspace is the main native window of the classic desktop lifetime.</summary>
public partial class App
{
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
        var frame = window.FrameSize is { } outer ? outer - window.ClientSize : default;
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

    /// <summary>Makes a successor workspace the application's main window when it replaces the current one.</summary>
    internal static void ReplaceMainWindow( Window current, Window successor )
    {
        if ( Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && ReferenceEquals( desktop.MainWindow, current ) )
        {
            desktop.MainWindow = successor;
        }
    }
}
