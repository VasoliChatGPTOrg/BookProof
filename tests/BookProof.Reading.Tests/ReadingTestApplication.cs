using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Vipl.BookProof.Reading.Tests;
using Vipl.BookProof.UI.Themes;

[ assembly: AvaloniaTestApplication( typeof( ReadingTestApplication ) ) ]

namespace Vipl.BookProof.Reading.Tests;

/// <summary>The headless application of this package's checks: the control templates and the layout metrics that its views need (#439).</summary>
public sealed class ReadingTestApplication : Application
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ReadingTestApplication>().UseHeadless( new() );

    public override void Initialize()
    {
        Styles.Add( new FluentTheme() );
        Styles.Add( new StudioMetrics() );
        Styles.Add( new ReadingModule().CreateStyles() );
    }
}
