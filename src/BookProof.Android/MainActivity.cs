using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using BookProofApp = Vipl.BookProof.App.App;

namespace Vipl.BookProof.Android;

/// <summary>Creates the application once per process and applies the bundled fonts.</summary>
[ Application( Icon = "@mipmap/ic_launcher" ) ]
public sealed class AndroidApp : AvaloniaAndroidApplication<BookProofApp>
{
    public AndroidApp( IntPtr javaReference, JniHandleOwnership transfer )
        : base( javaReference, transfer )
    {
    }

    protected override AppBuilder CustomizeAppBuilder( AppBuilder builder ) => BookProofApp.ConfigureFonts( base.CustomizeAppBuilder( builder ) );
}

/// <summary>The one activity; rotation and resizing keep the workspace instead of recreating it.</summary>
[ Activity( Label = "BookProof",
    Theme = "@style/Theme.AppCompat.Light.NoActionBar",
    MainLauncher = true,
    // The view itself makes room for the keyboard. A view that the system resizes as well would lose the height twice and turn a tablet into a phone (#573).
    WindowSoftInputMode = global::Android.Views.SoftInput.AdjustNothing,
    // Every change that the workspace can follow by itself. For any other one Android creates a new activity, which shows the same view (#518).
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Touchscreen | ConfigChanges.Locale | ConfigChanges.LayoutDirection
        | ConfigChanges.FontScale | ConfigChanges.FontWeightAdjustment | ConfigChanges.Density ) ]
public sealed class MainActivity : AvaloniaMainActivity
{
    private static readonly ( string Extra, string[] Arguments )[] SmokeChecks =
    [
        ( "org.bookproof.app.smoke", [ "--demo", "--smoke" ] ), ( "org.bookproof.app.smokefiles", [ "--demo", "--smoke-files" ] ),
        ( "org.bookproof.app.smokerestart", [ "--smoke-restart" ] )
    ];

    protected override void OnCreate( Bundle? savedInstanceState )
    {
        BookProofApp.StartupArguments = Intent?.GetBooleanExtra( "org.bookproof.app.demo", false ) == true ? [ "--demo" ] : [];
        // Each check of the smoke script has its own argument, and the first two work on the demo (#575).
        foreach ( var ( extra, arguments ) in SmokeChecks )
        {
            if ( Intent?.GetBooleanExtra( extra, false ) == true )
            {
                BookProofApp.StartupArguments = arguments;
            }
        }

        base.OnCreate( savedInstanceState );
    }
}
