using System.Globalization;
using System.Resources;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Lexicon.Localization;

internal static class StarDictText
{
    private static readonly ResourceManager Resources = new( "Vipl.BookProof.Lexicon.Localization.StarDictText", typeof( StarDictText ).Assembly );

    internal static string Message( string key, params object?[] arguments )
    {
        var template = Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
        return string.Format( CultureInfo.CurrentCulture, template, arguments );
    }
}
