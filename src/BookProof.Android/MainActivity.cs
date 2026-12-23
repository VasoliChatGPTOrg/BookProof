using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using BookProofApp = Vipl.BookProof.App.App;

namespace Vipl.BookProof.Android;

/// <summary>Creates the application once per process and applies the bundled fonts.</summary>
[ Application ]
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
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden ) ]
public sealed class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate( Bundle? savedInstanceState )
    {
        // The smoke check edits, exports and reopens the demo, so it always starts with it (#575).
        BookProofApp.StartupArguments = Asked( "org.bookproof.app.smoke" ) ? [ "--demo", "--smoke" ] : Asked( "org.bookproof.app.demo" ) ? [ "--demo" ] : [];
        base.OnCreate( savedInstanceState );
        return;

        bool Asked( string extra ) => Intent?.GetBooleanExtra( extra, false ) == true;
    }
}
