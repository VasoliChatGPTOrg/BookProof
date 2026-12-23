using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.RichContent.Localization;

/// <summary>The interface text of the rich content dialogs: images, tables, notes, page markers, anchors, cross-references and generated lists.</summary>
public static partial class RichContentText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.RichContent.Localization.RichContentText", typeof( RichContentText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
