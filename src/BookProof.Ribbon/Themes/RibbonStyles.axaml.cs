using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Ribbon.Themes;

/// <summary>The looks and the geometry of the ribbon and of the picker of workspaces and layouts.</summary>
public sealed class RibbonStyles : Styles
{
    public RibbonStyles() => AvaloniaXamlLoader.Load( this );
}
