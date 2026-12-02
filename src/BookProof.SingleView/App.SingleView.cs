using Avalonia.Controls.ApplicationLifetimes;

namespace BookProof.App;

/// <summary>The single-view host: the workspace fills the one native view of a browser tab or a mobile activity.</summary>
public partial class App
{
    /// <summary>Startup arguments of the platform head; a single view has no command line.</summary>
    public static string[] StartupArguments { get; set; } = [];

    /// <summary>A single view has no window to move, minimize or close, so the workspace draws no window buttons.</summary>
    internal static bool DrawsWindowChrome => false;

    private void ShowMainWindow()
    {
        if ( ApplicationLifetime is not ISingleViewApplicationLifetime single )
            return;
        var host = new SingleViewHost();
        single.MainView = host;
        CreateMainWindow( StartupArguments ).Show();
    }

    /// <summary>A successor workspace replaces the current one when it is shown; the view itself stays.</summary>
    internal static void ReplaceMainWindow( Window current, Window successor )
    {
    }
}
