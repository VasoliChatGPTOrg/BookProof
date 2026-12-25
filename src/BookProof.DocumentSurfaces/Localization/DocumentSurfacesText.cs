using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.DocumentSurfaces.Localization;

/// <summary>The text of the document views: the rendered book, its images and fonts, the ruler and the split and column handles.</summary>
public static partial class DocumentSurfacesText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.DocumentSurfaces.Localization.DocumentSurfacesText", typeof( DocumentSurfacesText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
