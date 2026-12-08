using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>
/// The thirty letters of the Serbian alphabet in Cyrillic and Latin and the spelling of whole words in the other script. Cyrillic љ, њ
/// and џ are written lj, nj and dž: in capitals among capitals (ЉУБАВ, LJUBAV), otherwise with one capital (Љубав, Ljubav). Latin lj,
/// nj and dž are one letter except where a prefix meets a root between their letters, as in nadživeti or injekcija; a short documented
/// list decides such words, and a pair right after one of those prefixes that the list does not decide is read as one letter and
/// reported. Prosodic accents stay on their letters, and ǆ, ǉ and ǌ count as the digraphs they stand for.
/// </summary>
internal static class SerbianScript
{
    /// <summary>The Cyrillic letters and their Latin spellings, in the order of the azbuka.</summary>
    private static readonly ( char Cyrillic, string Latin )[] Alphabet =
    [
        ( 'а', "a" ),
        ( 'б', "b" ),
        ( 'в', "v" ),
        ( 'г', "g" ),
        ( 'д', "d" ),
        ( 'ђ', "đ" ),
        ( 'е', "e" ),
        ( 'ж', "ž" ),
        ( 'з', "z" ),
        ( 'и', "i" ),
        ( 'ј', "j" ),
        ( 'к', "k" ),
        ( 'л', "l" ),
        ( 'љ', "lj" ),
        ( 'м', "m" ),
        ( 'н', "n" ),
        ( 'њ', "nj" ),
        ( 'о', "o" ),
        ( 'п', "p" ),
        ( 'р', "r" ),
        ( 'с', "s" ),
        ( 'т', "t" ),
        ( 'ћ', "ć" ),
        ( 'у', "u" ),
        ( 'ф', "f" ),
        ( 'х', "h" ),
        ( 'ц', "c" ),
        ( 'ч', "č" ),
        ( 'џ', "dž" ),
        ( 'ш', "š" )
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

    /// <summary>Combining accents of Serbian prosody that a letter keeps in the other script: grave, acute, circumflex, macron, double grave, inverted breve.</summary>
    private const string ProsodicAccents = "\u0300\u0301\u0302\u0304\u030F\u0311";
    private static readonly SearchValues<char> ProsodicAccentValues = SearchValues.Create( ProsodicAccents );

    /// <summary>Words a lone capital looks through, in each direction, for a neighbour that shows the case of the text.</summary>
    private const int NeighbourWordLimit = 3;

    /// <summary>Characters a lone capital looks through, in each direction, for those neighbouring words.</summary>
    private const int NeighbourContextLength = 256;

    /// <summary>A lowercase word start that decides whether the Latin pair at <paramref name="Offset"/> is one letter (<paramref name="Joined"/>) or two.</summary>
    private sealed record DigraphException( string Prefix, int Offset, bool Joined );

    /// <summary>
    /// Words whose Latin lj, nj or dž is decided explicitly, matched by their lowercase start; the longest matching start wins. The separate
    /// entries join a prefix and a root (nad|živeti, pod|žanr, in|jekcija, kon|jugacija, van|jezički, Tan|jug); the joined entries are common
    /// words that only look like them (konj, panj, inje, odžak, nadžak, vanjski).
    /// </summary>
    private static readonly DigraphException[] DigraphExceptions =
    [
        new( "nadživ", 2, false ),
        new( "odživ", 1, false ),
        new( "podživ", 2, false ),
        new( "predživ", 3, false ),
        new( "podžanr", 2, false ),
        new( "podžup", 2, false ),
        new( "predžel", 3, false ),
        new( "injekc", 1, false ),
        new( "injekt", 1, false ),
        new( "konjug", 2, false ),
        new( "konjunk", 2, false ),
        new( "konjekt", 2, false ),
        new( "vanjezič", 2, false ),
        new( "panjugoslov", 2, false ),
        new( "tanjug", 2, false ),
        new( "konj", 2, true ),
        new( "panj", 2, true ),
        new( "inje", 1, true ),
        new( "odža", 1, true ),
        new( "nadžak", 2, true ),
        new( "vanjsk", 2, true )
    ];

    /// <summary>
    /// Prefixes after which a Latin pair may start a new root: od-, nad-, pod- and pred- before ž; in-, kon-, van- and pan- before j. A pair
    /// right after one of them that no exception decides is read as one letter and reported as ambiguous.
    /// </summary>
    private static readonly string[] BoundaryPrefixes = [ "od", "nad", "pod", "pred", "in", "kon", "van", "pan" ];

    /// <summary>One Latin grapheme read as a composed letter, the prosodic accents over it and whether it was written composed.</summary>
    private readonly record struct LatinGrapheme( int Start, int Length, char Letter, string Accents, bool Composed );

    /// <summary>
    /// The whole <paramref name="word"/> in the other script: Latin for a word of Serbian Cyrillic letters, Cyrillic for
    /// one of Serbian Latin letters, or null when it is neither. A hyphenated word is spelled part by part.
    /// </summary>
    internal static string? OtherScript( string word ) =>
        ( CyrillicToLatin( word, 0, word.Length ) ?? LatinToCyrillic( word, 0, word.Length, out _ ) ) is { } letters ? Spelled( word, letters ) : null;

    /// <summary>
    /// The whole Latin <paramref name="word"/> in Cyrillic, or null when it has a character outside the Serbian Latin alphabet;
    /// <paramref name="ambiguous"/> tells whether a digraph after a prefix was read as one letter without an exception.
    /// </summary>
    internal static string? LatinWordToCyrillic( string word, out bool ambiguous ) =>
        LatinToCyrillic( word, 0, word.Length, out ambiguous ) is { } letters ? Spelled( word, letters ) : null;

    /// <summary>The word with each of its graphemes replaced by the spelling of <paramref name="letters"/>.</summary>
    private static string Spelled( string word, List<TypographyReplacement> letters )
    {
        var spelled = new StringBuilder( word );
        foreach ( var letter in letters.OrderByDescending( letter => letter.Start ) )
        {
            spelled.Remove( letter.Start, letter.Length ).Insert( letter.Start, letter.Text );
        }

        return spelled.ToString();
    }

    /// <summary>
    /// The Latin spelling of each grapheme of the Cyrillic word text[start..end), or null when the word has a character outside the
    /// Serbian Cyrillic alphabet. Digits and underscores stay as written.
    /// </summary>
    internal static List<TypographyReplacement>? CyrillicToLatin( string text, int start, int end ) =>
        TypographyText.SpellGraphemes( text, start, end, ( index, length ) => LatinGraphemeSpelling( text, index, length ) );

    /// <summary>The Latin spelling of the Cyrillic grapheme text[index..index+length), the grapheme itself for a digit or underscore, or null.</summary>
    private static string? LatinGraphemeSpelling( string text, int index, int length )
    {
        var grapheme = text.Substring( index, length );
        var decomposed = grapheme.Normalize( NormalizationForm.FormD );
        if ( char.IsNumber( decomposed[ 0 ] ) || decomposed[ 0 ] == '_' )
            return grapheme;
        if ( !LatinSpelling.TryGetValue( char.ToLowerInvariant( decomposed[ 0 ] ), out var spelling ) || decomposed.AsSpan( 1 ).ContainsAnyExcept( ProsodicAccentValues ) )
            return null;
        if ( char.IsUpper( decomposed[ 0 ] ) )
        {
            spelling = spelling.Length == 1 ? spelling.ToUpperInvariant() : CapitalSpelling( spelling, text, index, index + length );
        }
        return WithAccents( spelling, decomposed[ 1 .. ], grapheme.IsNormalized() );
    }

    /// <summary>
    /// The Cyrillic letter of each Latin letter or digraph of the word text[start..end), or null when the word has a character outside the
    /// Serbian Latin alphabet; <paramref name="ambiguous"/> tells whether a digraph after a prefix was read as one letter without an exception.
    /// </summary>
    internal static List<TypographyReplacement>? LatinToCyrillic( string text, int start, int end, out bool ambiguous )
    {
        ambiguous = false;
        var graphemes = new List<LatinGrapheme>();
        for ( var index = start; index < end; )
        {
            var length = StringInfo.GetNextTextElementLength( text.AsSpan( index, end - index ) );
            if ( LatinLetter( text.Substring( index, length ) ) is not { } letter )
                return null;
            graphemes.Add( letter with
            {
                Start = index,
                Length = length
            } );
            index += length;
        }

        var word = string.Concat( graphemes.Select( grapheme => char.ToLowerInvariant( grapheme.Letter ) ) );
        var letters = new List<TypographyReplacement>();
        for ( var position = 0; position < word.Length; )
        {
            var joined = ReadsAsDigraph( word, position, out var cyrillic, out var uncertain );
            if ( !joined && !CyrillicOfLetter.TryGetValue( word[ position ], out cyrillic ) )
                return null;
            ambiguous |= uncertain;
            var first = graphemes[ position ];
            var last = graphemes[ position + ( joined ? 1 : 0 ) ];
            var capital = char.IsLower( first.Letter ) ? cyrillic : char.ToUpperInvariant( cyrillic );
            var accents = joined ? first.Accents + last.Accents : first.Accents;
            letters.Add( new( first.Start, last.Start + last.Length - first.Start, WithAccents( capital.ToString(), accents, first.Composed ) ) );
            position += joined ? 2 : 1;
        }
        return letters;
    }

    /// <summary>
    /// A two-letter spelling of one capital letter: in capitals among capitals and otherwise with one capital, so ЉУБАВ is LJUBAV and
    /// Љубав is Ljubav. A capital standing alone, such as the initial in Љ. Ристић, follows the nearest neighbouring word of two letters.
    /// </summary>
    internal static string CapitalSpelling( string spelling, string text, int start, int end ) =>
        NeighbourLetterIsCapital( text, start, end ) ?? InCapitals( text, start, end )
            ? spelling.ToUpperInvariant()
            : char.ToUpperInvariant( spelling[ 0 ] ) + spelling[ 1 .. ];

    /// <summary>Whether the nearest word of two or more letters after text[start..end), or else before it, is written in capitals.</summary>
    internal static bool InCapitals( string text, int start, int end ) =>
        NeighbourWordCase( text, end, 1, Math.Min( text.Length, end + NeighbourContextLength ) ) ??
        NeighbourWordCase( text, start - 1, - 1, Math.Max( - 1, start - 1 - NeighbourContextLength ) ) ?? false;

    /// <summary>The Latin grapheme as one letter of the alphabet with the prosodic accents over it, or null when it is none.</summary>
    private static LatinGrapheme? LatinLetter( string grapheme )
    {
        var composed = grapheme.Normalize();
        if ( composed.Length == 1 && IsLatinLetter( composed[ 0 ] ) )
            return new( 0, 0, composed[ 0 ], "", true );
        var decomposed = grapheme.Normalize( NormalizationForm.FormD );
        for ( var split = decomposed.Length - 1; split > 0 && ProsodicAccents.Contains( decomposed[ split ] ); split -- )
        {
            var letter = decomposed[ .. split ].Normalize();
            if ( letter.Length == 1 && IsLatinLetter( letter[ 0 ] ) )
                return new( 0, 0, letter[ 0 ], decomposed[ split .. ], grapheme.IsNormalized() );
        }
        return null;
    }

    private static bool IsLatinLetter( char character ) => CyrillicOfLetter.ContainsKey( char.ToLowerInvariant( character ) );

    /// <summary>A letter with its accents, composed when the source letter was written composed.</summary>
    private static string WithAccents( string letter, string accents, bool composed ) =>
        accents.Length == 0 ? letter : composed ? ( letter + accents ).Normalize() : letter + accents;

    /// <summary>Whether the lowercase word has a digraph at <paramref name="position"/> that reads as one letter, and whether that reading needs review.</summary>
    private static bool ReadsAsDigraph( string word, int position, out char letter, out bool ambiguous )
    {
        ambiguous = false;
        letter = '\0';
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

    /// <summary>Whether the letter right after the capital, or else right before it, is a capital; null when no letter of its word touches it.</summary>
    private static bool? NeighbourLetterIsCapital( string text, int start, int end )
    {
        if ( end < text.Length && char.IsLetter( text[ end ] ) )
            return char.IsUpper( text[ end ] );
        var previous = start - 1;
        while ( previous >= 0 && TypographyText.IsCombiningMark( text[ previous ] ) )
        {
            previous --;
        }
        return previous >= 0 && char.IsLetter( text[ previous ] ) ? char.IsUpper( text[ previous ] ) : null;
    }

    /// <summary>
    /// Whether the nearest word of two or more letters from <paramref name="index"/> in the direction of <paramref name="step"/> is in
    /// capitals; null when none lies within <see cref="NeighbourWordLimit"/> words before <paramref name="limit"/>.
    /// </summary>
    private static bool? NeighbourWordCase( string text, int index, int step, int limit )
    {
        for ( var words = 0; words < NeighbourWordLimit; words ++ )
        {
            while ( index != limit && !char.IsLetter( text[ index ] ) )
            {
                index += step;
            }
            var letters = 0;
            var lower = false;
            while ( index != limit && ( char.IsLetter( text[ index ] ) || TypographyText.IsCombiningMark( text[ index ] ) ) )
            {
                if ( char.IsLetter( text[ index ] ) )
                {
                    letters ++;
                    lower |= !char.IsUpper( text[ index ] );
                }
                index += step;
            }
            switch ( letters )
            {
                case >= 2:
                    return !lower;
                case 0:
                    return null;
            }
        }
        return null;
    }
}
