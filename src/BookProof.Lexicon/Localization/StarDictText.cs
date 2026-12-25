using System.Globalization;
using System.Resources;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Lexicon.Localization;

internal static partial class StarDictText
{
    internal static string Message( string key, params object?[] arguments )
    {
        return string.Format( CultureInfo.CurrentCulture, Get( key ), arguments );
    }
}
