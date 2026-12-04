using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Core;

internal sealed record TypographyReplacement( int Start, int Length, string Text );

internal static class TypographyRules
{
    /// <summary>The opening and closing double and single quotation marks of one convention.</summary>
    internal sealed record Quotes( char DoubleOpen, char DoubleClose, char SingleOpen, char SingleClose );

    private static readonly Quotes EnglishQuotes = new( '“', '”', '‘', '’' );
    private static readonly Quotes LowHighQuotes = new( '„', '“', '‚', '‘' );
    private static readonly Quotes GuillemetQuotes = new( '«', '»', '‹', '›' );

    internal static IEnumerable<TypographyReplacement> Diacritics( string text )
    {
        var elements = StringInfo.GetTextElementEnumerator( text );
        while ( elements.MoveNext() )
        {
            var before = elements.GetTextElement();
            var after = before.Normalize( NormalizationForm.FormC );
            if ( before != after )
            {
                yield return new( elements.ElementIndex, before.Length, after );
            }
        }
    }

    internal static IEnumerable<TypographyReplacement> Substitute( string text, OcrSubstitution rule )
    {
        for ( var offset = 0; offset <= text.Length - rule.From.Length; )
        {
            var found = text.IndexOf( rule.From, offset, StringComparison.Ordinal );
            if ( found < 0 )
            {
                yield break;
            }
            if ( rule.From != rule.To )
            {
                yield return new( found, rule.From.Length, rule.To );
            }
            offset = found + rule.From.Length;
        }
    }

    internal static IEnumerable<TypographyReplacement> SmartQuotes( string text, string language, QuoteConvention convention )
    {
        var quotes = QuoteCharacters( language, convention );
        var doubleOpen = false;
        var singleOpen = false;
        for ( var index = 0; index < text.Length; index ++ )
        {
            var character = text[ index ];
            if ( character == '"' )
            {
                doubleOpen = Opening( text, index, doubleOpen );
                yield return new( index, 1, ( doubleOpen ? quotes.DoubleOpen : quotes.DoubleClose ).ToString() );
            }
            else if ( character == '\'' )
            {
                var contraction = index > 0 && index + 1 < text.Length && char.IsLetterOrDigit( text[ index - 1 ] ) && char.IsLetterOrDigit( text[ index + 1 ] );
                var omittedYear = index + 1 < text.Length && char.IsDigit( text[ index + 1 ] );
                if ( contraction || omittedYear )
                {
                    yield return new( index, 1, "’" );
                    continue;
                }
                singleOpen = Opening( text, index, singleOpen );
                yield return new( index, 1, ( singleOpen ? quotes.SingleOpen : quotes.SingleClose ).ToString() );
            }
            else if ( character == quotes.DoubleOpen )
            {
                doubleOpen = true;
            }
            else if ( character == quotes.DoubleClose )
            {
                doubleOpen = false;
            }
            else if ( character == quotes.SingleOpen )
            {
                singleOpen = true;
            }
            else if ( character == quotes.SingleClose )
            {
                singleOpen = false;
            }
        }
    }

    private static bool Opening( string text, int index, bool opened )
    {
        if ( index == 0 || char.IsWhiteSpace( text[ index - 1 ] ) || "([{—–".Contains( text[ index - 1 ] ) )
            return true;
        if ( index + 1 == text.Length || char.IsWhiteSpace( text[ index + 1 ] ) || ".,;:!?)]}".Contains( text[ index + 1 ] ) )
            return false;
        return !opened;
    }

    private static Quotes QuoteCharacters( string language, QuoteConvention convention ) => convention switch
    {
        QuoteConvention.LanguageDefault => LanguageQuotes( language ) ?? throw new InvalidDataException( ErrorText.SelectQuoteConvention ),
        QuoteConvention.English => EnglishQuotes,
        QuoteConvention.LowHigh => LowHighQuotes,
        QuoteConvention.Guillemets => GuillemetQuotes,
        _ => throw new InvalidDataException( ErrorText.SelectQuoteConvention )
    };

    /// <summary>The quotation marks a language uses by default: English “…”, Serbian and German „…“, French «…»; null for any other language.</summary>
    internal static Quotes? LanguageQuotes( string language ) => LanguageTag.NormalizeOrNull( language )?.Split( '-' )[ 0 ] switch
    {
        "en" => EnglishQuotes,
        "sr" or "de" => LowHighQuotes,
        "fr" => GuillemetQuotes,
        _ => null
    };

    internal static IEnumerable<TypographyReplacement> NonbreakingWords( string text, ImmutableArray<string> words )
    {
        for ( var index = 1; index + 1 < text.Length; index ++ )
        {
            if ( text[ index ] != ' ' || char.IsWhiteSpace( text[ index + 1 ] ) )
                continue;
            if ( FollowsWord( text, index, words ) )
            {
                yield return new( index, 1, SourceCharacters.NonbreakingSpace.ToString() );
            }
        }
    }

    /// <summary>Whether one of <paramref name="words"/> ends right before the space at <paramref name="space"/> as a whole word.</summary>
    private static bool FollowsWord( string text, int space, ImmutableArray<string> words ) => words.Any( word =>
        space >= word.Length && text.AsSpan( space - word.Length, word.Length ).Equals( word, StringComparison.OrdinalIgnoreCase )
        && ( space == word.Length || !char.IsLetterOrDigit( text[ space - word.Length - 1 ] ) ) );

    internal static IEnumerable<TypographyReplacement> SoftHyphens( string text ) => text
        .Select( ( character, index ) => ( character, index ) )
        .Where( item => item.character == SourceCharacters.SoftHyphen )
        .Select( item => new TypographyReplacement( item.index, 1, "" ) );
}
