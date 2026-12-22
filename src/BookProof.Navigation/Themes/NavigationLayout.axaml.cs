using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Navigation.Themes;

/// <summary>Geometry and styles of the Find panel, the contents list and the book views.</summary>
public sealed class NavigationLayout : Styles
{
    public NavigationLayout() => AvaloniaXamlLoader.Load( this );
}
