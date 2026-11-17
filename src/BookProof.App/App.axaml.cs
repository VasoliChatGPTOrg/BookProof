using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace BookProof.App;

public partial class App:Application
{
    // Text presenters can request $Default before inheriting a control's font.
    // Always resolve that request to a bundled font, including on font-minimal desktops.
    public static AppBuilder ConfigureFonts( AppBuilder builder )=>builder.WithInterFont( )
        .With( new FontManagerOptions
        {
            DefaultFamilyName = "fonts:Inter#Inter"
        } );

    public override void Initialize( )
    {
        CrashReporting.InstallDispatcher( );
        AvaloniaXamlLoader.Load( this );
    }
    internal static Window CreateMainWindow( string[ ] args )
    {
        var preview = Array.IndexOf( args, "--mockup" );
        if ( preview >= 0 )
            return new StudioWindow( preview + 1 < args.Length ? args[ preview + 1 ]:"compare" );
        var window = new StudioWindow( "compare", false );
        if ( args.Contains( "--demo" ) )
        {
            window.Opened += async ( _, _ )=>
            {
                try
                {
                    window.StartupTask = window.LoadDemoLiveAsync( );
                    await window.StartupTask;
                }
                catch ( Exception ex )
                {
                    window.GlobalStatus.Text = "Demo could not be loaded: " + ex.Message;
                }
            };
        }

        return window;
    }

    public override void OnFrameworkInitializationCompleted( )
    {
        if ( ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop )
        {
            desktop.MainWindow = CreateMainWindow( desktop.Args ?? [ ] );
        }
        base.OnFrameworkInitializationCompleted( );
    }
}
