using Avalonia;

namespace BookProof.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    public static AppBuilder BuildAvaloniaApp() => App.ConfigureFonts(AppBuilder.Configure<App>().UsePlatformDetect()).LogToTrace();
}
