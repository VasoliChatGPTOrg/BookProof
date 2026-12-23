using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.EpubStructure.Localization;

/// <summary>The interface text of the publication structure dialogs: metadata, manifest, contents, page list, file names and the publication dashboard.</summary>
public static partial class EpubStructureText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.EpubStructure.Localization.EpubStructureText", typeof( EpubStructureText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
