using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.Lexicon.Localization;

public static partial class DictionaryUiText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Lexicon.Localization.DictionaryUiText", typeof( DictionaryUiText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}
