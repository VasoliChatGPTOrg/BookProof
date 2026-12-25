using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Navigation.Localization;

/// <summary>Labels for book contents, notes, resources, Find results and Search Everywhere groups.</summary>
public static partial class NavigationText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Navigation.Localization.NavigationText", typeof( NavigationText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
