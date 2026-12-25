using Vipl.BookProof.App.Tests;

// #667. The suite runs on the standard runner. One application serves every check, as one window session does for a reader.
[ assembly: AvaloniaTestApplication( typeof( GuiApplication ) ) ]
[ assembly: AvaloniaTestIsolation( AvaloniaTestIsolationLevel.PerAssembly ) ]
[ assembly: CaptureConsole ]
[ assembly: CollectionBehavior( DisableTestParallelization = true ) ]
[ assembly: AssemblyFixture( typeof( GuiDataFolder ) ) ]
[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]

namespace Vipl.BookProof.App.Tests;

/// <summary>Configures the application on the headless platform with real Skia drawing.</summary>
internal static class GuiApplication
{
    public static AppBuilder BuildAvaloniaApp()
    {
        PseudoLanguage.Install();
        // #521: the available languages are read once, so the languages are there before any check asks, whatever runs first.
        StudioRuntime.InstallLanguages();
        return App.ConfigureFonts( AppBuilder.Configure<App>().UseHeadless( new AvaloniaHeadlessPlatformOptions
        {
            UseHeadlessDrawing = false
        } ).UseSkia() );
    }
}

/// <summary>The private data folder of a run. It exists before the application starts and is removed after the last check.</summary>
public sealed class GuiDataFolder : IDisposable
{
    private readonly string _path = Directory.CreateTempSubdirectory( "bookproof-ui-" ).FullName;

    public GuiDataFolder() => Environment.SetEnvironmentVariable( "XDG_DATA_HOME", _path );

    public void Dispose() => Directory.Delete( _path, true );
}
