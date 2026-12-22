using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Reading.Themes;

/// <summary>The looks and the geometry of the clean reading view and the annotation colors.</summary>
public sealed class ReadingLayout : Styles
{
    public ReadingLayout() => AvaloniaXamlLoader.Load( this );
}
