using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.UI.Themes;

/// <summary>Shared layout metrics with platform-specific touch overrides.</summary>
public sealed class StudioMetrics : Styles
{
    public StudioMetrics() => AvaloniaXamlLoader.Load( this );
}
