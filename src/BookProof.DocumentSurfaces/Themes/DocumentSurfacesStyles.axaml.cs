using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.DocumentSurfaces.Themes;

/// <summary>The appearance of the document views DocumentSurfaces owns: the page, the ruler and the editable paragraph.</summary>
public sealed class DocumentSurfacesStyles : Styles
{
    public DocumentSurfacesStyles() => AvaloniaXamlLoader.Load( this );
}
