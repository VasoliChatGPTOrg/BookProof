using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Navigation.Localization;

/// <summary>Text of the Find panel, its results and the Search Everywhere groups that Navigation owns.</summary>
public static partial class NavigationText
{
    public static ResourceManager Resources { get; } = new( "Vipl.BookProof.Navigation.Localization.NavigationText", typeof( NavigationText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
