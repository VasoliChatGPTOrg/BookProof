using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SkiaSharp;

namespace Vipl.BookProof.App;

/// <summary>The single-view host: the workspace fills the one native view of a browser tab or a mobile activity.</summary>
public partial class App
{
    /// <summary>Startup arguments of the platform head; a single view has no command line.</summary>
    public static string[] StartupArguments { get; set; } = [];

    /// <summary>Asks the platform to let the application finish some work in the background. iOS suspends it at once otherwise.</summary>
    public static Action<Task> KeepRunning { get; set; } = static _ =>
    {
    };

    /// <summary>A single view has no window to move, minimize or close, so the workspace draws no window buttons.</summary>
    internal static bool DrawsWindowChrome => false;

    private void ShowMainWindow()
    {
        if ( ApplicationLifetime is IActivityApplicationLifetime activity )
        {
            activity.MainViewFactory = RetainedSingleView();
        }
        else if ( ApplicationLifetime is ISingleViewApplicationLifetime single )
        {
            single.MainView = CreateSingleView();
        }

        this.TryGetFeature<IActivatableLifetime>()?.Deactivated += KeepWork;
    }

    internal static void KeepWork( object? sender, ActivatedEventArgs change )
    {
        if ( change.Kind == ActivationKind.Background && SingleViewHost.Current.Workspace is StudioWindow studio )
        {
            KeepRunning( LeaveScreenAsync( studio ) );
        }
    }

    /// <summary>
    /// Run 52107945868 (#518): Android 16 and 17 ended the application for its memory while their file picker was open. The memory that the
    /// workspace no longer uses goes back to the system once its work is safe. A browser tab keeps running, so it does not wait for this.
    /// </summary>
    private static async Task LeaveScreenAsync( StudioWindow studio )
    {
        await studio.KeepWorkAsync();
        if ( !OperatingSystem.IsBrowser() )
        {
            await Task.Run( static () =>
            {
                SKGraphics.PurgeAllCaches();
                GC.Collect( GC.MaxGeneration, GCCollectionMode.Aggressive, true, true );
            } );
        }
    }

    /// <summary>
    /// Android destroys its activity and creates another one in the same process when the person changes the system's
    /// language, its font size or its display size. The new activity shows the view of the old one again, so the open book,
    /// its drafts, reading positions and undo history stay. A view that another activity still shows is not taken from it.
    /// </summary>
    internal static Func<SingleViewHost> RetainedSingleView()
    {
        SingleViewHost? view = null;
        return () =>
        {
            if ( view is not { Parent: null, Workspace: StudioWindow } )
                return view = CreateSingleView();
            view.Loaded += ShowAgain;
            return view;
        };

        static void ShowAgain( object? sender, RoutedEventArgs args )
        {
            var view = ( SingleViewHost ) sender!;
            view.Loaded -= ShowAgain;
            if ( view.Workspace is StudioWindow studio )
            {
                studio.Events.Start( studio.ShowAgainAsync );
            }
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
            if ( window is StudioWindow workspace && PackagedCheck.For( StartupArguments, workspace ) is { } check )
            {
                // #691. The driver waits for workspace events to finish, so it cannot be one of them.
                var driver = new EventWork( workspace.ReportEventFailure );
                workspace.Opened += ( _, _ ) => driver.Start( check );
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
