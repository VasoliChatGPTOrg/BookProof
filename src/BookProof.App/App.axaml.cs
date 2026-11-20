using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;

namespace BookProof.App;

public partial class App : Application
{
    // Text presenters can request $Default before inheriting a control's font.
    // Always resolve that request to a bundled font, including on font-minimal desktops.
    public static AppBuilder ConfigureFonts( AppBuilder builder ) => builder.WithInterFont()
        .With( new FontManagerOptions
        {
            DefaultFamilyName = "fonts:Inter#Inter"
        } );

    public override void Initialize()
    {
        CrashReporting.InstallDispatcher();
        AvaloniaXamlLoader.Load( this );
    }

    internal static Window CreateMainWindow( string[] args, Action<IServiceCollection>? configure = null )
    {
        var runtime = StudioRuntime.Create( configure: configure );
        try
        {
            runtime.UiLanguage.Apply();
            return CreateMainWindow( args, runtime );
        }
        catch
        {
            runtime.Dispose();
            throw;
        }
    }

    private static Window CreateMainWindow( string[] args, StudioRuntime runtime )
    {
        var preview = Array.IndexOf( args, "--mockup" );
        if ( preview >= 0 )
            return new StudioWindow( runtime, preview + 1 < args.Length ? args[ preview + 1 ] : "edit", mockup: true );
        var window = new StudioWindow( runtime );
        if ( !args.Contains( "--demo" ) )
        {
            window.Opened += async ( _, _ ) => await window.OfferRecoveryAsync();
        }
        else
        {
            window.Opened += async ( _, _ ) =>
            {
                try
                {
                    window.StartupTask = window.LoadDemoLiveAsync();
                    await window.StartupTask;
                }
                catch ( Exception ex )
                {
                    window.GlobalStatus.Text = UiText.Format( UiText.DemoLoadFailed, ex.Message );
                }
            };
        }

        return window;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        StudioAppearance.FollowPlatform( this );
        if ( ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop )
        {
            desktop.MainWindow = CreateMainWindow( desktop.Args ?? [] );
        }
        base.OnFrameworkInitializationCompleted();
    }
}
