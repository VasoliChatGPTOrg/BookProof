using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace BookProof.App;

public partial class App : Application
{
    // Text presenters can request $Default before inheriting a control's font.
    // Always resolve that request to a bundled font, including on font-minimal desktops.
    public static AppBuilder ConfigureFonts(AppBuilder builder) => builder.WithInterFont()
        .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });

    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            var preview = Array.IndexOf(args, "--mockup");
            desktop.MainWindow = preview >= 0
                ? new StudioWindow(preview + 1 < args.Length ? args[preview + 1] : "compare")
                : args.Contains("--studio") ? new StudioWindow("compare", false) : new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
