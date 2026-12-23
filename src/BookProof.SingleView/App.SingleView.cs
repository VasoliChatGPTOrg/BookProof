using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.VisualTree;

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

    /// <summary>The host fits every window into the view, so the limits that the desktop application takes from its screen are discarded here.</summary>
    internal static readonly Action<Window, Window> KeepOnScreen = static ( _, _ ) =>
    {
    };

    /// <summary>A dialog covers the whole view here, so no window beside it has to wait for it.</summary>
    internal static readonly Func<Window, Window?> DialogAbove = static _ => null;

    /// <summary>The control in a floating window, which is a layer above the workspace here, that has the keyboard.</summary>
    internal static Control? KeyboardBeside( Window owner ) => TopLevel.GetTopLevel( owner )?.FocusManager.GetFocusedElement() is Control focused &&
        focused.FindAncestorOfType<Window>( true ) is { } window && !ReferenceEquals( window, owner ) ? focused : null;

    /// <summary>Gives the keyboard to a control that lost it while its floating window waited, if nothing else has it.</summary>
    internal static void ReturnKeyboard( Control control )
    {
        if ( TopLevel.GetTopLevel( control )?.FocusManager.GetFocusedElement() is null )
        {
            control.Focus();
        }
    }

    /// <summary>A window returns the keyboard by itself here as it closes.</summary>
    internal static readonly Action<Window, Window> LeaveKeyboardToOwner = static ( _, _ ) =>
    {
    };

    /// <inheritdoc cref="LeaveKeyboardToOwner" />
    internal static Task<T> AskAsync<T>( Window owner, Func<TopLevel, Task<T>> ask ) => ask( TopLevel.GetTopLevel( owner )! );
}
