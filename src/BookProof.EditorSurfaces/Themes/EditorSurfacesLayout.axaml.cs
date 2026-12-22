using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.EditorSurfaces.Themes;

/// <summary>The looks and the geometry of the document panes and their headers.</summary>
public sealed class EditorSurfacesLayout : Styles
{
    public EditorSurfacesLayout() => AvaloniaXamlLoader.Load( this );
}
