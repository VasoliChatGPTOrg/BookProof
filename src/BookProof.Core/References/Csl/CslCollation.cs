using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>
/// The culture-invariant collation of CSL sort keys. It never consults the operating system or the current culture, so the same
/// data sorts the same on every platform.
/// <list type="number">
/// <item>Primary: letters by alphabet position, ignoring case and, outside the alphabet's own letters, diacritics; digits before
/// letters; white space before both; other punctuation ignored. A Serbian rendering uses the Serbian alphabet of its script, with
/// dž, lj and nj as single letters: abeceda order (a b c č ć d dž đ … z ž) for sr-Latn and azbuka order (а б в г д ђ … ч џ ш)
/// for sr-Cyrl, and text in the other Serbian script sorts as its transliteration. Other renderings use the Latin base letters
/// a–z and then every other letter by code point.</item>
/// <item>Secondary: the lowercase NFC text by code point, which orders diacritics and puts Latin before Cyrillic among keys that
/// are otherwise equal.</item>
/// <item>Tertiary: the text by code point, which orders case.</item>
/// </list>
/// </summary>
internal sealed class CslCollation
{
    private const char Space = '\u0001';
    private const char DigitBase = 'Ā';
    private const char LetterBase = 'က';
    private const char OtherLetter = '耀';

    private static readonly string[] LatinAlphabet =
    [
        "a",
        "b",
        "c",
        "č",
        "ć",
        "d",
        "dž",
        "đ",
        "e",
        "f",
        "g",
        "h",
        "i",
        "j",
        "k",
        "l",
        "lj",
        "m",
        "n",
        "nj",
        "o",
        "p",
        "q",
        "r",
        "s",
        "š",
        "t",
        "u",
        "v",
        "w",
        "x",
        "y",
        "z",
        "ž"
    ];

    private static readonly string[] CyrillicAlphabet =
    [
        "а",
        "б",
        "в",
        "г",
        "д",
        "ђ",
        "е",
        "ж",
        "з",
        "и",
        "ј",
        "к",
        "л",
        "љ",
        "м",
        "н",
        "њ",
        "о",
        "п",
        "р",
        "с",
        "т",
        "ћ",
        "у",
        "ф",
        "х",
        "ц",
        "ч",
        "џ",
        "ш"
    ];

    /// <summary>The Serbian Latin letter of each Cyrillic letter, in azbuka order.</summary>
    private static readonly string[] LatinInCyrillicOrder =
    [
        "a",
        "b",
        "v",
        "g",
        "d",
        "đ",
        "e",
        "ž",
        "z",
        "i",
        "j",
        "k",
        "l",
        "lj",
        "m",
        "n",
        "nj",
        "o",
        "p",
        "r",
        "s",
        "t",
        "ć",
        "u",
        "f",
        "h",
        "c",
        "č",
        "dž",
        "š"
    ];

    /// <summary>Serbian Cyrillic letters and the Serbian Latin letters they transliterate to.</summary>
    private static readonly FrozenDictionary<string, string> CyrillicToLatin = CyrillicAlphabet
        .Zip( LatinInCyrillicOrder )
        .ToFrozenDictionary( pair => pair.First, pair => pair.Second, StringComparer.Ordinal );

    /// <summary>Unicode's single-character digraphs, read as the letters they stand for.</summary>
    private static readonly FrozenDictionary<char, string> DigraphCharacters = new Dictionary<char, string>
    {
        [ 'ǆ' ] = "dž",
        [ 'ǉ' ] = "lj",
        [ 'ǌ' ] = "nj"
    }.ToFrozenDictionary();

    internal static readonly CslCollation Root = new( null );
    internal static readonly CslCollation SerbianLatin = new( Weights( LatinAlphabet, letter => CyrillicToLatin.FirstOrDefault( entry => entry.Value == letter ).Key ) );
    internal static readonly CslCollation SerbianCyrillic = new( Weights( CyrillicAlphabet, letter => CyrillicToLatin[ letter ] ) );

    /// <summary>Letters, including digraphs, with their primary weights; null for the root collation.</summary>
    private readonly FrozenDictionary<string, char>? _alphabet;

    private CslCollation( FrozenDictionary<string, char>? alphabet ) => _alphabet = alphabet;

    internal static CslCollation For( string language )
    {
        var subtags = language.Split( '-' );
        if ( !subtags[ 0 ].Equals( "sr", StringComparison.OrdinalIgnoreCase ) )
            return Root;
        return subtags.Contains( "Cyrl", StringComparer.OrdinalIgnoreCase ) ? SerbianCyrillic : SerbianLatin;
    }

    /// <summary>Each letter of the alphabet, and its counterpart in the other script, weighted by its position.</summary>
    private static FrozenDictionary<string, char> Weights( string[] alphabet, Func<string, string?> counterpart )
    {
        var weights = new Dictionary<string, char>( StringComparer.Ordinal );
        for ( var index = 0; index < alphabet.Length; index ++ )
        {
            var weight = ( char ) ( LetterBase + index );
            weights[ alphabet[ index ] ] = weight;
            if ( counterpart( alphabet[ index ] ) is { } other )
            {
                weights.TryAdd( other, weight );
            }
        }
        return weights.ToFrozenDictionary( StringComparer.Ordinal );
    }

    internal int Compare( string left, string right )
    {
        var primary = string.CompareOrdinal( Primary( left ), Primary( right ) );
        if ( primary != 0 )
            return primary;
        var secondary = string.CompareOrdinal( Secondary( left ), Secondary( right ) );
        return secondary != 0 ? secondary : string.CompareOrdinal( left, right );
    }

    private static string Secondary( string text ) => text.Normalize( NormalizationForm.FormC ).ToLowerInvariant();

    internal string Primary( string text )
    {
        var source = Secondary( text );
        var key = new StringBuilder( source.Length );
        var index = 0;
        while ( index < source.Length )
        {
            if ( _alphabet is not null && Letter( source, index ) is { } letter )
            {
                key.Append( _alphabet[ letter ] );
                index += DigraphCharacters.ContainsKey( source[ index ] ) ? 1 : letter.Length;
                continue;
            }
            AppendFolded( key, source[ index ] );
            index ++;
        }
        return key.ToString();
    }

    /// <summary>The longest alphabet letter at the index: a digraph, a Unicode digraph character or a single letter.</summary>
    private string? Letter( string source, int index )
    {
        if ( DigraphCharacters.TryGetValue( source[ index ], out var digraph ) )
            return digraph;
        if ( index + 1 < source.Length && _alphabet!.ContainsKey( source.Substring( index, 2 ) ) )
            return source.Substring( index, 2 );
        var single = source[ index ].ToString();
        return _alphabet!.ContainsKey( single ) ? single : null;
    }

    /// <summary>A character outside the alphabet: its base letter without diacritics, a digit, a word space or nothing.</summary>
    private void AppendFolded( StringBuilder key, char character )
    {
        if ( char.IsWhiteSpace( character ) )
        {
            key.Append( Space );
            return;
        }
        if ( character is >= '0' and <= '9' )
        {
            key.Append( ( char ) ( DigitBase + character - '0' ) );
            return;
        }
        if ( !char.IsLetter( character ) )
            return;
        var decomposed = character.ToString().Normalize( NormalizationForm.FormD );
        var baseLetter = decomposed.FirstOrDefault( part => CharUnicodeInfo.GetUnicodeCategory( part ) != UnicodeCategory.NonSpacingMark );
        if ( _alphabet is not null && _alphabet.TryGetValue( baseLetter.ToString(), out var weight ) )
        {
            key.Append( weight );
        }
        else if ( _alphabet is null && baseLetter is >= 'a' and <= 'z' )
        {
            key.Append( ( char ) ( LetterBase + baseLetter - 'a' ) );
        }
        else
        {
            key.Append( OtherLetter ).Append( baseLetter == default ? character : baseLetter );
        }
    }
}
