using Avalonia;
using Avalonia.Headless;
using Vipl.BookProof.Review.Tests;
using Vipl.BookProof.UI.Themes;

[ assembly: AvaloniaTestApplication( typeof( ReviewTestApplication ) ) ]

namespace Vipl.BookProof.Review.Tests;

/// <summary>The headless application of this package's checks, with the layout metrics that its views read (#581, #656).</summary>
public sealed class ReviewTestApplication : Application
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ReviewTestApplication>().UseHeadless( new() );

    public override void Initialize()
    {
        Styles.Add( new StudioMetrics() );
        Styles.Add( new ReviewModule().CreateStyles() );
    }
}
