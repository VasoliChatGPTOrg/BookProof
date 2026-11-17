using Avalonia;

namespace BookProof.App;

internal static class Program
{
    [ STAThread ]
    public static int Main( string[ ] args )=>CrashReporting.Run( ( )=>
    {
        if ( args.FirstOrDefault( ) == "--verify-distribution" )
        {
            DistributionVerification.Run( args.ElementAtOrDefault( 1 ) );
            return;
        }
        BuildAvaloniaApp( ).StartWithClassicDesktopLifetime( args );
    } );
    public static AppBuilder BuildAvaloniaApp( )=>App.ConfigureFonts( AppBuilder.Configure<App>( ).UsePlatformDetect( ) ).LogToTrace( );
}
