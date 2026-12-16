using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.UI.Themes;

/// <summary>Studio theme variants and shared visual styles.</summary>
public sealed class StudioPalette : Styles
{
    public StudioPalette() => AvaloniaXamlLoader.Load( this );
}
