using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Publishing.Localization;

/// <summary>Localized labels for the publication checks, panel and readiness dashboard.</summary>
public static partial class PublishingText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Publishing.Localization.PublishingText", typeof( PublishingText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
