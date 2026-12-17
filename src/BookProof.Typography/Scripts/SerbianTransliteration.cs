using Vipl.BookProof.Typography.Localization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Typography;

/// <summary>
/// Previews Serbian transliteration between Cyrillic and Latin in the author text of an XHTML source. Only text whose nearest xml:lang
/// or lang is Serbian changes, or text without a language when <c>includeUnspecified</c> is set; text already declared in the target
/// script (sr-Latn, sr-Cyrl), other languages, code, keyboard input, sample output, variables, preformatted text, web and e-mail
/// addresses and Roman numerals stay as written. A word converts as a whole or not at all: a word with a character outside the Serbian
/// alphabet, or with a letter that markup splits, stays and is listed as unchanged, while an ambiguous digraph or a word that may be a
/// Roman numeral is converted by the documented rules and its change carries a warning.
/// </summary>
public static partial class SerbianTransliteration
{
    /// <summary>Roman numerals in their standard capital form, from I to MMMCMXCIX.</summary>
    [ GeneratedRegex( "^(?=[MDCLXVI])M{0,3}(?:CM|CD|D?C{0,3})(?:XC|XL|L?X{0,3})(?:IX|IV|V?I{0,3})$", RegexOptions.CultureInvariant ) ]
    private static partial Regex RomanNumeral();

    /// <summary>Roman numerals that are also Serbian words or initials when written in capitals: the single letters, MI, VI, LI and DIV.</summary>
    private static readonly string[] NumeralLookalikes = [ "I", "V", "X", "L", "C", "D", "M", "MI", "VI", "LI", "DIV" ];

    /// <summary>How a Latin word in Serbian text reads when it is spelled like a Roman numeral.</summary>
    private enum NumeralReading
    {
        Word, Numeral, UncertainWord
    }

    public static SourceCleanupPreview Preview( string source, int anchor, int active, bool toCyrillic, bool includeUnspecified, CancellationToken ct = default )
    {
        var review = new TextReview( source );
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            if ( !Converts( group.Language, toCyrillic, includeUnspecified ) )
                continue;
            var addresses = group.Addresses();
            foreach ( var ( start, end ) in WordsOf( group ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( !TypographyText.Overlaps( addresses, start, end ) )
                {
                    Convert( review, group, start, end, toCyrillic );
                }
            }
        }
        return review.Preview( ct );
    }

    /// <summary>Whether text in <paramref name="language"/> is Serbian that is not already declared in the target script.</summary>
    private static bool Converts( string language, bool toCyrillic, bool includeUnspecified )
    {
        if ( language.Length == 0 )
            return includeUnspecified;
        var subtags = language.Split( '-' );
        return subtags[ 0 ].Equals( "sr", StringComparison.OrdinalIgnoreCase ) &&
            !subtags.Skip( 1 ).Contains( toCyrillic ? "Cyrl" : "Latn", StringComparer.OrdinalIgnoreCase );
    }

    /// <summary>
    /// The words of the group: runs of letters, marks, digits and underscores, split where markup separates letters from digits, as in a
    /// note number after a word (reč&lt;sup&gt;1&lt;/sup&gt;), so the word itself still converts.
    /// </summary>
    private static IEnumerable<( int Start, int End )> WordsOf( TypographyText group )
    {
        foreach ( Match word in TypographyText.Words().Matches( group.Text ) )
        {
            var start = word.Index;
            for ( var index = word.Index + 1; index < word.Index + word.Length; index ++ )
            {
                if ( IsDigitLike( group.Text[ index - 1 ] ) == IsDigitLike( group.Text[ index ] ) || !group.Separated( index ) )
                    continue;
                yield return ( start, index );
                start = index;
            }
            yield return ( start, word.Index + word.Length );
        }
    }

    private static bool IsDigitLike( char character ) => char.IsNumber( character ) || character == '_';

    private static void Convert( TextReview review, TypographyText group, int start, int end, bool toCyrillic )
    {
        var text = group.Text;
        var script = toCyrillic ? CharacterScripts.Script.Latin : CharacterScripts.Script.Cyrillic;
        if ( !text[ start .. end ].Any( character => char.IsLetter( character ) && CharacterScripts.Of( character ) == script ) )
            return;
        var reading = toCyrillic ? ReadNumeral( text, start, end ) : NumeralReading.Word;
        if ( reading == NumeralReading.Numeral )
            return;

        var ambiguous = false;
        var letters = toCyrillic ? SerbianScript.LatinToCyrillic( text, start, end, out ambiguous ) : SerbianScript.CyrillicToLatin( text, start, end );
        if ( letters is null )
        {
            review.Keep( group, start, end - start, TypographyErrors.SerbianTransliterationChange, TypographyErrors.TransliterationOutsideAlphabet );
            return;
        }
        var warning = ambiguous ? TypographyErrors.TransliterationAmbiguousDigraph
            : reading == NumeralReading.UncertainWord ? TypographyErrors.TransliterationPossibleRomanNumeral : null;
        review.Change( group, start, end - start, letters, TypographyErrors.SerbianTransliterationChange, warning );
    }

    /// <summary>
    /// Reads a Latin word that is spelled like a Roman numeral. A numeral in standard capitals stays in Latin letters; one that is also a
    /// Serbian word or initial is a numeral only right after a name, as in Petar I, and otherwise a word. The word is reported when the
    /// other reading stays open: after a name but before a full stop (Jovan M. Jovanović, Petar I.) or among words in capitals (RAT I MIR).
    /// </summary>
    private static NumeralReading ReadNumeral( string text, int start, int end )
    {
        var word = text[ start .. end ];
        if ( !RomanNumeral().IsMatch( word ) )
            return NumeralReading.Word;
        if ( !NumeralLookalikes.Contains( word ) )
            return NumeralReading.Numeral;
        var afterName = PreviousWord( text, start ) is { Length: > 1 } previous && char.IsUpper( previous[ 0 ] ) && previous.Skip( 1 ).Any( char.IsLower );
        var initial = word.Length == 1 && end < text.Length && text[ end ] == '.';
        if ( afterName && !initial )
            return NumeralReading.Numeral;
        return afterName || SerbianScript.InCapitals( text, start, end ) ? NumeralReading.UncertainWord : NumeralReading.Word;
    }

    /// <summary>The word that ends right before <paramref name="start"/> with only spaces between them, or null.</summary>
    private static string? PreviousWord( string text, int start )
    {
        var end = start;
        while ( end > 0 && char.IsWhiteSpace( text[ end - 1 ] ) )
        {
            end --;
        }
        var begin = end;
        while ( begin > 0 && char.IsLetter( text[ begin - 1 ] ) )
        {
            begin --;
        }
        return end == start || begin == end ? null : text[ begin .. end ];
    }
}
