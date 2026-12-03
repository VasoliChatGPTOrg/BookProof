using System.Runtime.Versioning;

[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]

namespace Vipl.BookProof.App.Tests;

/// <summary>Starts the application on the headless platform with real Skia drawing and a private data folder.</summary>
internal static class HeadlessApplication
{
    /// <summary>Runs a GUI program against the started application and removes its data folder afterwards.</summary>
    internal static int Run( string folderPrefix, Func<string, int> program )
    {
        var temp = Path.Combine( Path.GetTempPath(), folderPrefix + Guid.NewGuid().ToString( "N" ) );
        Directory.CreateDirectory( temp );
        Environment.SetEnvironmentVariable( "XDG_DATA_HOME", temp );
        try
        {
            Vipl.BookProof.App.App.ConfigureFonts( AppBuilder.Configure<Vipl.BookProof.App.App>().UseHeadless( new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            } ).UseSkia() ).SetupWithoutStarting();
            return program( temp );
        }
        finally
        {
            Directory.Delete( temp, true );
        }
    }
}
