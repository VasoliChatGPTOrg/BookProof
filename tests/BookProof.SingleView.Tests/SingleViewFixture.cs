using Vipl.BookProof.App.Tests;
using BookProofApp = Vipl.BookProof.App.App;
using Vipl.BookProof.SingleView.Tests;
using Vipl.BookProof.View.TestFixtures;

[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]
[ assembly: AvaloniaTestApplication( typeof( SingleViewFixture ) ) ]
[ assembly: AvaloniaTestIsolation( AvaloniaTestIsolationLevel.PerTest ) ]

namespace Vipl.BookProof.SingleView.Tests;

/// <summary>Runs the single-view UI with real Skia, private settings and one optional capture manifest (#399, #667).</summary>
public sealed class SingleViewFixture : IDisposable
{
    private readonly string? _previous = Environment.GetEnvironmentVariable( "XDG_DATA_HOME" );
    private readonly DirectoryInfo _data = Directory.CreateTempSubdirectory( "bookproof-single-view-" );

    internal GuiCaptureReport? Report { get; }

    public SingleViewFixture()
    {
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_SINGLE_VIEW_CAPTURES" ) is { Length: > 0 } output )
        {
            Report = new( output );
        }
        Environment.SetEnvironmentVariable( "XDG_DATA_HOME", _data.FullName );
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        PseudoLanguage.Install();
        // #521: the available languages are read once, so the languages are there before any check asks, whatever runs first.
        Vipl.BookProof.App.Startup.StudioRuntime.InstallLanguages();
        return BookProofApp.ConfigureFonts( AppBuilder.Configure<BookProofApp>()
            .UseHeadless( new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            } ).UseSkia() );
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable( "XDG_DATA_HOME", _previous );
        _data.Delete( true );
        Report?.Save();
    }
}
