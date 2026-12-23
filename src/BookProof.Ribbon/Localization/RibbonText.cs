using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Ribbon.Localization;

/// <summary>Labels of the ribbon pages that several workspaces share.</summary>
public static partial class RibbonText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Ribbon.Localization.RibbonText", typeof( RibbonText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
