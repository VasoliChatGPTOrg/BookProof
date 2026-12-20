using System.Globalization;
using System.Resources;

namespace Vipl.BookProof.Core.Localization;

public static class ErrorText
{
    /// <summary>The text of a key of any catalog in a stated language, for text that follows the book's language instead of the interface's.</summary>
    public static string Lookup( ResourceManager catalog, string key, CultureInfo culture ) =>
        catalog.GetString( key, culture ) ?? throw new MissingManifestResourceException( key );

    public static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, arguments );
}
