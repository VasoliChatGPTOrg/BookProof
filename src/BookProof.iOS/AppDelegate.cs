using Avalonia;
using Avalonia.iOS;
using Foundation;
using UIKit;
using BookProofApp = Vipl.BookProof.App.App;

namespace Vipl.BookProof.iOS;

/// <summary>Starts the single-view application with the bundled fonts.</summary>
[ Register( "AppDelegate" ) ]
public sealed class AppDelegate : AvaloniaAppDelegate<BookProofApp>
{
    protected override AppBuilder CustomizeAppBuilder( AppBuilder builder ) => BookProofApp.ConfigureFonts( base.CustomizeAppBuilder( builder ) );
}

internal static class Program
{
    private static void Main( string[] args )
    {
        // Each check of the smoke script has its own argument, and the first two work on the demo (#575).
        BookProofApp.StartupArguments = args.Contains( "--smoke-restart" ) ? [ "--smoke-restart" ]
            : args.FirstOrDefault( argument => argument is "--smoke" or "--smoke-files" ) is { } check ? [ "--demo", check ]
            : args.Contains( "--demo" ) ? [ "--demo" ] : [];
        BookProofApp.KeepRunning = KeepRunning;
        UIApplication.Main( args, null, typeof( AppDelegate ) );
    }

    /// <summary>iOS suspends an application as soon as it leaves the screen, unless the application asks for the time to finish.</summary>
    private static void KeepRunning( Task work )
    {
        var application = UIApplication.SharedApplication;
        var permission = UIApplication.BackgroundTaskInvalid;
        permission = application.BeginBackgroundTask( End );
        work.GetAwaiter().OnCompleted( End );
        return;

        // The system calls this too when its time is over, and wants every permission returned once.
        void End()
        {
            if ( permission == UIApplication.BackgroundTaskInvalid )
                return;
            application.EndBackgroundTask( permission );
            permission = UIApplication.BackgroundTaskInvalid;
        }
    }
}
