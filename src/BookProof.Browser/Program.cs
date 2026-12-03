using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using BookProofApp = Vipl.BookProof.App.App;

[ assembly: SupportedOSPlatform( "browser" ) ]

namespace Vipl.BookProof.Browser;

internal static class Program
{
    /// <summary>The element of index.html that receives the application's canvas.</summary>
    private const string HostElementId = "out";

    private static Task Main( string[] args )
    {
        // A ?demo query opens the bundled sample book; documents the user opens stay in the browser.
        BookProofApp.StartupArguments = args.Any( argument => argument.Contains( "demo", StringComparison.OrdinalIgnoreCase ) ) ? [ "--demo" ] : [];
        return BuildAvaloniaApp().StartBrowserAppAsync( HostElementId );
    }

    public static AppBuilder BuildAvaloniaApp() => BookProofApp.ConfigureFonts( AppBuilder.Configure<BookProofApp>() );
}
