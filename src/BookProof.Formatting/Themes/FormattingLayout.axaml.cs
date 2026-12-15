using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Formatting.Themes;

/// <summary>The layout metrics and window geometry of the dialogs Formatting owns; the XAML compiler fills it from the markup.</summary>
public sealed class FormattingLayout : Styles
{
    public FormattingLayout() => AvaloniaXamlLoader.Load( this );
}
