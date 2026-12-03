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
            desktop.MainWindow = CreateMainWindow( desktop.Args ?? [] );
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
