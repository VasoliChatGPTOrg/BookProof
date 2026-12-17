using System.Globalization;
using System.Resources;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Core.Localization;

public static partial class ErrorText
{
    public static string Lookup( string key, CultureInfo culture ) => Lookup( Resources, key, culture );

    /// <summary>The text of a key of any catalog in a stated language, for text that follows the book's language instead of the interface's.</summary>
    public static string Lookup( ResourceManager catalog, string key, CultureInfo culture ) =>
        catalog.GetString( key, culture ) ?? throw new MissingManifestResourceException( key );

    public static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, arguments );
}
