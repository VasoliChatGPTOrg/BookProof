using Avalonia;
using Avalonia.iOS;
using Foundation;
using UIKit;

namespace Vipl.BookProof.iOS;

/// <summary>Starts the single-view application with the bundled fonts.</summary>
[ Register( "AppDelegate" ) ]
public sealed class AppDelegate : AvaloniaAppDelegate<Vipl.BookProof.App.App>
{
    protected override AppBuilder CustomizeAppBuilder( AppBuilder builder ) => Vipl.BookProof.App.App.ConfigureFonts( base.CustomizeAppBuilder( builder ) );
}

internal static class Program
{
    private static void Main( string[] args ) => UIApplication.Main( args, null, typeof( AppDelegate ) );
}
