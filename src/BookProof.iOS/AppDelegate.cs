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
        // The smoke check edits, exports and reopens the demo, so it always starts with it (#575).
        BookProofApp.StartupArguments = args.Contains( "--smoke" ) ? [ "--demo", "--smoke" ] : args.Contains( "--demo" ) ? [ "--demo" ] : [];
        UIApplication.Main( args, null, typeof( AppDelegate ) );
    }
}
