using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>A single Avalonia dispatcher for the synchronous view checks in one module test executable.</summary>
public static class ViewTestHost
{
    /// <summary>Load only the resources supplied by the module under test. No Studio or platform head is started.</summary>
    public static void Start( params Func<Styles>[] layouts )
    {
        // Keep the runner's continuations independent of a dispatcher that never enters its event loop.
        var previous = SynchronizationContext.Current;
        try
        {
            AppBuilder.Configure<Application>().UseHeadless( new AvaloniaHeadlessPlatformOptions() ).SetupWithoutStarting();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext( previous );
        }
        foreach ( var create in layouts )
        {
            Application.Current!.Styles.Add( create() );
        }
    }

    /// <summary>Show the view with its registered names just as a dialog host does, on the module's headless platform.</summary>
    public static Window Show( Control view, NameScope names )
    {
        var window = new Window
        {
            Content = view
        };
        NameScope.SetNameScope( window, names );
        window.Show();
        return window;
    }
}
