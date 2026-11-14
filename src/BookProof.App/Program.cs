using Avalonia;

namespace BookProof.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => CrashReporting.Run(()=>BuildAvaloniaApp().StartWithClassicDesktopLifetime(args));
    public static AppBuilder BuildAvaloniaApp() => App.ConfigureFonts(AppBuilder.Configure<App>().UsePlatformDetect()).LogToTrace();
}
