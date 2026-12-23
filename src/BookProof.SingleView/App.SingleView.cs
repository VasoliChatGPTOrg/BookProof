using Avalonia.Controls.ApplicationLifetimes;

namespace Vipl.BookProof.App;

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
            activity.MainViewFactory = CreateSingleView;
        }
        else if ( ApplicationLifetime is ISingleViewApplicationLifetime single )
        {
            single.MainView = CreateSingleView();
        }
    }

    /// <summary>
    /// The view a platform head shows. The workspace is created when the view joins the platform's visual tree, because
    /// only then can its constructor resolve the application's resources and styles.
    /// </summary>
    internal static SingleViewHost CreateSingleView()
    {
        var host = new SingleViewHost();
        void Start( object? sender, VisualTreeAttachmentEventArgs args )
        {
            host.AttachedToVisualTree -= Start;
            // The layout metrics of the form factor are in place before the workspace reads them while it is built.
            host.UpdateFormFactor();
            var window = CreateMainWindow( StartupArguments );
            if ( StartupArguments.Contains( PackagedWorkflow.Argument ) && window is StudioWindow workspace )
            {
                workspace.Opened += ( _, _ ) => workspace.Events.Start( () => PackagedWorkflow.RunAsync( workspace ) );
            }

            window.Show();
        }

        host.AttachedToVisualTree += Start;
        return host;
    }

    /// <summary>
    /// A successor workspace replaces the current one when it is shown and the view itself stays, so the workspaces that
    /// the desktop application hands its main window between are discarded here.
    /// </summary>
    internal static readonly Action<Window, Window> ReplaceMainWindow = static ( _, _ ) =>
    {
    };
}
