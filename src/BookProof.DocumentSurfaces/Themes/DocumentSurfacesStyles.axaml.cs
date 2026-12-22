using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.DocumentSurfaces.Themes;

/// <summary>The appearance of the document views DocumentSurfaces owns: the document tabs, the page, the ruler, the editable paragraph and the rendered preview.</summary>
public sealed class DocumentSurfacesStyles : Styles
{
    public DocumentSurfacesStyles() => AvaloniaXamlLoader.Load( this );
}
