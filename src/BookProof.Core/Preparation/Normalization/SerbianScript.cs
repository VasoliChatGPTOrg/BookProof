using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>One converted letter of a word: its range in the text, its spelling in the other script and whether that spelling needs review.</summary>
internal readonly record struct ScriptLetter( int Start, int Length, string Replacement, bool Ambiguous );

/// <summary>
/// The thirty letters of the Serbian alphabet in Cyrillic and Latin and the conversion of whole words between the two scripts. Cyrillic
/// љ, њ and џ are written lj, nj and dž: in capitals among capitals (ЉУБАВ, LJUBAV), otherwise with one capital (Љубав, Ljubav). Latin
/// lj, nj and dž are one letter except where two morphemes meet between their letters, as in nadživeti or injekcija; a short documented
/// list decides such words, and a pair right after a listed prefix that the list does not decide is converted as one letter and marked
/// ambiguous. A word converts only when every character in it belongs to the alphabet of its script.
/// </summary>
internal static partial class SerbianScript
{
    /// <summary>The Cyrillic letters and their Latin spellings, in the order of the azbuka.</summary>
    private static readonly ( char Cyrillic, string Latin )[] Alphabet =
    [
        ( 'а', "a" ), ( 'б', "b" ), ( 'в', "v" ), ( 'г', "g" ), ( 'д', "d" ), ( 'ђ', "đ" ), ( 'е', "e" ), ( 'ж', "ž" ), ( 'з', "z" ), ( 'и', "i" ),
        ( 'ј', "j" ), ( 'к', "k" ), ( 'л', "l" ), ( 'љ', "lj" ), ( 'м', "m" ), ( 'н', "n" ), ( 'њ', "nj" ), ( 'о', "o" ), ( 'п', "p" ), ( 'р', "r" ),
        ( 'с', "s" ), ( 'т', "t" ), ( 'ћ', "ć" ), ( 'у', "u" ), ( 'ф', "f" ), ( 'х', "h" ), ( 'ц', "c" ), ( 'ч', "č" ), ( 'џ', "dž" ), ( 'ш', "š" )
    ];

    private static readonly FrozenDictionary<char, string> LatinSpelling = Alphabet.ToFrozenDictionary( letter => letter.Cyrillic, letter => letter.Latin );

    /// <summary>The Cyrillic letter of each single Latin letter and of ǆ, ǉ and ǌ, the code points that write a digraph as one character.</summary>
    private static readonly FrozenDictionary<char, char> CyrillicOfLetter = Alphabet
        .Where( letter => letter.Latin.Length == 1 )
        .Select( letter => KeyValuePair.Create( letter.Latin[ 0 ], letter.Cyrillic ) )
        .Concat( [ KeyValuePair.Create( 'ǆ', 'џ' ), KeyValuePair.Create( 'ǉ', 'љ' ), KeyValuePair.Create( 'ǌ', 'њ' ) ] )
        .ToFrozenDictionary();

    /// <summary>The Cyrillic letter of each Latin digraph: lj, nj and dž.</summary>
    private static readonly FrozenDictionary<string, char>.AlternateLookup<ReadOnlySpan<char>> CyrillicOfDigraph = Alphabet
        .Where( letter => letter.Latin.Length == 2 )
        .ToFrozenDictionary( letter => letter.Latin, letter => letter.Cyrillic, StringComparer.Ordinal )
        .GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Combining accents of Serbian prosody that a Cyrillic letter keeps in Latin: grave, acute, circumflex, macron, double grave, inverted breve.</summary>
    private const string ProsodicAccents = "\u0300\u0301\u0302\u0304\u030F\u0311";

    /// <summary>A lowercase word start that decides whether the Latin pair at <paramref name="Offset"/> is one letter (<paramref name="Joined"/>) or two.</summary>
    private sealed record DigraphException( string Prefix, int Offset, bool Joined );

    /// <summary>
    /// Words whose Latin lj, nj or dž is decided explicitly, matched by their lowercase start; the longest matching start wins. The separate
    /// entries join a prefix and a root (nad|živeti, pod|žanr, in|jekcija, kon|jugacija, van|jezički, Tan|jug); the joined entries are common
    /// words that only look like them (konj, panj, inje, odžak, nadžak, vanjski).
    /// </summary>
    private static readonly DigraphException[] DigraphExceptions =
    [
        new( "nadživ", 2, false ), new( "odživ", 1, false ), new( "podživ", 2, false ), new( "predživ", 3, false ), new( "podžanr", 2, false ),
        new( "podžup", 2, false ), new( "predžel", 3, false ), new( "injekc", 1, false ), new( "injekt", 1, false ), new( "konjug", 2, false ),
        new( "konjunk", 2, false ), new( "konjekt", 2, false ), new( "vanjezič", 2, false ), new( "panjugoslov", 2, false ), new( "tanjug", 2, false ),
        new( "konj", 2, true ), new( "panj", 2, true ), new( "inje", 1, true ), new( "odža", 1, true ), new( "nadžak", 2, true ), new( "vanjsk", 2, true )
    ];

    /// <summary>
    /// Prefixes after which a Latin pair may start a new morpheme: od-, nad-, pod- and pred- before ž; in-, kon-, van- and pan- before j. A
    /// pair right after one of them that no exception decides is converted as one letter and reported as ambiguous.
    /// </summary>
    private static readonly string[] BoundaryPrefixes = [ "od", "nad", "pod", "pred", "in", "kon", "van", "pan" ];

    /// <summary>Words: runs of letters, combining marks, digits and underscores. A word converts as a whole or not at all.</summary>
    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}_]+", RegexOptions.CultureInvariant ) ]
    internal static partial Regex Words();

    internal static bool IsCyrillic( char character ) => character is >= '\u0400' and <= '\u052F';

    internal static bool IsLatin( char character ) => char.IsLetter( character ) && ( character <= '\u024F' || character is >= '\u1E00' and <= '\u1EFF' );

    /// <summary>Whether two characters spell a Latin digraph, whatever their case.</summary>
    internal static bool IsLatinDigraph( ReadOnlySpan<char> pair )
    {
        if ( pair.Length != 2 )
            return false;
        Span<char> lower = stackalloc char[ 2 ];
        pair.ToLowerInvariant( lower );
        return CyrillicOfDigraph.ContainsKey( lower );
    }

    /// <summary>The Latin spelling of a Cyrillic word, or null when it has a character outside the Serbian Cyrillic alphabet.</summary>
    internal static string? ToLatinWord( string word ) => Spell( CyrillicToLatin( word, 0, word.Length ) );

    /// <summary>The Cyrillic spelling of a Latin word, or null when it has a character outside the Serbian Latin alphabet.</summary>
    internal static string? ToCyrillicWord( string word ) => Spell( LatinToCyrillic( word, 0, word.Length ) );

    private static string? Spell( List<ScriptLetter>? letters ) => letters is null ? null : string.Concat( letters.Select( letter => letter.Replacement ) );

    /// <summary>The Latin letters of the Cyrillic word text[start..end), or null when the word has a character outside the alphabet.</summary>
    internal static List<ScriptLetter>? CyrillicToLatin( string text, int start, int end )
    {
        var letters = new List<ScriptLetter>();
        for ( var index = start; index < end; )
        {
            var length = StringInfo.GetNextTextElementLength( text.AsSpan( index, end - index ) );
            if ( LatinLetter( text, index, length ) is not { } latin )
                return null;
            letters.Add( new( index, length, latin, false ) );
            index += length;
        }
        return letters;
    }

    /// <summary>The Latin spelling of one Cyrillic letter with the prosodic accents it carries, or null for any other character.</summary>
    private static string? LatinLetter( string text, int index, int length )
    {
        var element = text.Substring( index, length );
        var decomposed = element.Normalize( NormalizationForm.FormD );
        if ( !LatinSpelling.TryGetValue( char.ToLowerInvariant( decomposed[ 0 ] ), out var spelling ) || decomposed.AsSpan( 1 ).ContainsAnyExcept( ProsodicAccents ) )
            return null;
        if ( char.IsUpper( decomposed[ 0 ] ) )
        {
            spelling = spelling.Length == 1 ? spelling.ToUpperInvariant() : LetterCase.Capitalize( spelling, text, index, index + length );
        }

        var marks = decomposed[ 1 .. ];
        return marks.Length > 0 && element.IsNormalized() ? ( spelling + marks ).Normalize() : spelling + marks;
    }

    /// <summary>The Cyrillic letters of the Latin word text[start..end), or null when the word has a character outside the alphabet.</summary>
    internal static List<ScriptLetter>? LatinToCyrillic( string text, int start, int end )
    {
        if ( ComposedLetters( text, start, end ) is not { } composed )
            return null;
        var word = string.Concat( composed.Select( letter => char.ToLowerInvariant( letter.Letter ) ) );
        var letters = new List<ScriptLetter>();
        for ( var position = 0; position < word.Length; )
        {
            var count = ReadsAsDigraph( word, position, out var cyrillic, out var ambiguous ) ? 2 : 1;
            if ( count == 1 && !CyrillicOfLetter.TryGetValue( word[ position ], out cyrillic ) )
                return null;
            var ( first, last ) = ( composed[ position ], composed[ position + count - 1 ] );
            var letter = char.IsLower( first.Letter ) ? cyrillic : char.ToUpperInvariant( cyrillic );
            letters.Add( new( first.Start, last.Start + last.Length - first.Start, letter.ToString(), ambiguous ) );
            position += count;
        }
        return letters;
    }

    /// <summary>The composed character of each grapheme in text[start..end), so that c with a combining caron reads as č; null when one does not compose.</summary>
    private static List<( int Start, int Length, char Letter )>? ComposedLetters( string text, int start, int end )
    {
        var letters = new List<( int Start, int Length, char Letter )>();
        for ( var index = start; index < end; )
        {
            var length = StringInfo.GetNextTextElementLength( text.AsSpan( index, end - index ) );
            var composed = length == 1 ? text.AsSpan( index, 1 ) : text.Substring( index, length ).Normalize().AsSpan();
            if ( composed.Length != 1 )
                return null;
            letters.Add( ( index, length, composed[ 0 ] ) );
            index += length;
        }
        return letters;
    }

    /// <summary>Whether the lowercase word has a digraph at <paramref name="position"/> that reads as one letter, and whether that reading needs review.</summary>
    private static bool ReadsAsDigraph( string word, int position, out char letter, out bool ambiguous )
    {
        ambiguous = false;
        letter = default;
        if ( position + 1 >= word.Length || !CyrillicOfDigraph.TryGetValue( word.AsSpan( position, 2 ), out letter ) )
            return false;
        var decided = DigraphExceptions
            .Where( exception => exception.Offset == position && word.StartsWith( exception.Prefix, StringComparison.Ordinal ) )
            .MaxBy( exception => exception.Prefix.Length );
        if ( decided is not null )
            return decided.Joined;
        ambiguous = BoundaryPrefixes.Any( prefix => prefix.Length == position + 1 && word.StartsWith( prefix, StringComparison.Ordinal ) );
        return true;
    }
}
