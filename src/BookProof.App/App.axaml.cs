using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.UI.Typesetting;

namespace Vipl.BookProof.App;

public partial class App : Application
{
    // The emulator smoke check (scripts/smoke_android.sh) reads this diagnostic after the demo workspace is ready.
    // It is a fixed contract with that script, not interface text.
    private const string DemoLoadedDiagnostic = "BookProof demo loaded.";

    /// <summary>The fonts of Chinese, Japanese and Korean, which are read only for such a language on a system without one (#521).</summary>
    private const string LargeFonts = "avares://BookProof/Assets/Fonts/";

    // Text presenters can request $Default before inheriting a control's font.
    // Always resolve that request to a bundled font, including on font-minimal desktops.
    public static AppBuilder ConfigureFonts( AppBuilder builder ) => SeparateSpaceFormatter.Use( builder ).WithInterFont()
        .ConfigureFonts( fonts => InterfaceFonts.Register( fonts, file => AssetLoader.Open( new( LargeFonts + file ) ) ) )
        .With( new FontManagerOptions
        {
            DefaultFamilyName = "fonts:Inter#Inter"
        } );

    public override void Initialize()
    {
        CrashReporting.InstallDispatcher();
        AvaloniaXamlLoader.Load( this );
        Styles.AddRange( FullStudioModules.Modules.OfType<IStyledModule>().Select( module => module.CreateStyles() ) );
        Styles.Add( new StudioStates() );
        FluentAccent.Follow( this );
        RowMenus.FollowHeldRows();
        CutChoices.ShowWhole();
        NumberFields.NameParts();
        RemovedViewboxes.ReleaseStyles();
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

    private static StudioWindow CreateMainWindow( string[] args, StudioRuntime runtime )
    {
        var preview = Array.IndexOf( args, "--mockup" );
        if ( preview >= 0 )
            return new StudioWindow( runtime, preview + 1 < args.Length ? args[ preview + 1 ] : "edit", mockup: true );
        var window = new StudioWindow( runtime );
        if ( !args.Contains( "--demo" ) )
        {
            window.Opened += ( _, _ ) => window.Events.Start( window.OfferRecoveryAsync );
        }
        else
        {
            window.Opened += ( _, _ ) => window.Events.Start( async () =>
            {
                try
                {
                    window.StartupTask = window.LoadDemoLiveAsync();
                    await window.StartupTask;
                    Console.WriteLine( DemoLoadedDiagnostic );
                }
                catch ( Exception ex )
                {
                    window.GlobalStatus.Text = UiText.Format( UiText.DemoLoadFailed, FailureReason.Of( ex ) );
                }
            } );
        }

        return window;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        StudioAppearance.FollowPlatform( this );
        ShowMainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
