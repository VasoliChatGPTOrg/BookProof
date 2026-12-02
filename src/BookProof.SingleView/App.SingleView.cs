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
        // Android can create its activity more than once, so it asks for a view each time; the browser and iOS keep one.
        if ( ApplicationLifetime is IActivityApplicationLifetime activity )
        {
            activity.MainViewFactory = CreateView;
        }
        else if ( ApplicationLifetime is ISingleViewApplicationLifetime single )
        {
            single.MainView = CreateView();
        }
    }

    private static Control CreateView()
    {
        var host = new SingleViewHost();
        CreateMainWindow( StartupArguments ).Show();
        return host;
    }

    /// <summary>A successor workspace replaces the current one when it is shown; the view itself stays.</summary>
    internal static void ReplaceMainWindow( Window current, Window successor )
    {
    }
}
