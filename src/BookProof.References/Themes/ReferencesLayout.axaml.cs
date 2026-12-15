using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.References.Themes;

/// <summary>The layout metrics and window geometry of the dialogs References owns; the XAML compiler fills it from the markup.</summary>
public sealed class ReferencesLayout : Styles
{
    public ReferencesLayout() => AvaloniaXamlLoader.Load( this );
}
