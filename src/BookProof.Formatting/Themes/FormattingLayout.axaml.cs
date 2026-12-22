using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Formatting.Themes;

/// <summary>The looks and the layout metrics of the dialogs, the style galleries and the font choices Formatting owns; the XAML compiler fills it from the markup.</summary>
public sealed class FormattingLayout : Styles
{
    public FormattingLayout() => AvaloniaXamlLoader.Load( this );
}
