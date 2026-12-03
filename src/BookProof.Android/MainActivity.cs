using Android.App;
using Android.Content.PM;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace Vipl.BookProof.Android;

/// <summary>Creates the application once per process and applies the bundled fonts.</summary>
[ Application ]
public sealed class AndroidApp : AvaloniaAndroidApplication<Vipl.BookProof.App.App>
{
    public AndroidApp( IntPtr javaReference, JniHandleOwnership transfer )
        : base( javaReference, transfer )
    {
    }

    protected override AppBuilder CustomizeAppBuilder( AppBuilder builder ) => Vipl.BookProof.App.App.ConfigureFonts( base.CustomizeAppBuilder( builder ) );
}

/// <summary>The one activity; rotation and resizing keep the workspace instead of recreating it.</summary>
[ Activity( Label = "BookProof",
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    MainLauncher = true,
    WindowSoftInputMode = global::Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden ) ]
public sealed class MainActivity : AvaloniaMainActivity
{
}
