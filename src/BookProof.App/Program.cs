namespace Vipl.BookProof.App;

internal static class Program
{
    [ STAThread ]
    public static int Main( string[] args ) => CrashReporting.Run( () =>
    {
        if ( args.FirstOrDefault() == DistributionVerification.Flag )
        {
            DistributionVerification.RunAsync( args.ElementAtOrDefault( 1 ) ).GetAwaiter().GetResult();
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime( args );
    } );

    private static AppBuilder BuildAvaloniaApp() => App.ConfigureFonts( AppBuilder.Configure<App>().UsePlatformDetect() ).LogToTrace();
}
