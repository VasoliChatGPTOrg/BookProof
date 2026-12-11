using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App.Lexicon;

internal static partial class DictionaryUiText
{
    internal static ResourceManager Resources { get; } = new( "Vipl.BookProof.App.Lexicon.DictionaryUiText", typeof( DictionaryUiText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
