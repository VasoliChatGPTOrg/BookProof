using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Automation.Themes;

/// <summary>The layout metrics and window geometry of the dialogs Automation owns; the XAML compiler fills it from the markup.</summary>
public sealed class AutomationLayout : Styles
{
    public AutomationLayout() => AvaloniaXamlLoader.Load( this );
}
