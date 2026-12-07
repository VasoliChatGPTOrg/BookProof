using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Core;

internal sealed record TypographyReplacement( int Start, int Length, string Text );

internal static class TypographyRules
{
    internal const string Ellipsis = "…";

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

    /// <summary>The straight quotation marks of the text paired into the marks of the language or convention; marks without a partner stay.</summary>
    internal static IEnumerable<TypographyReplacement> SmartQuotes( string text, string language, QuoteConvention convention ) =>
        QuotePairing.Pair( text, QuoteCharacters( language, convention ), [] ).Replacements;

    /// <summary>
    /// The documented dash and ellipsis rule of smart punctuation: exactly two hyphen-minus signs become an en dash (10--20) and exactly
    /// three an em dash; exactly three full stops become an ellipsis. Longer runs, such as a line of hyphens or four dots, stay as written.
    /// </summary>
    internal static IEnumerable<TypographyReplacement> DashesAndEllipses( string text )
    {
        for ( var index = 0; index < text.Length; )
        {
            var end = index + 1;
            while ( end < text.Length && text[ end ] == text[ index ] )
            {
                end ++;
            }
            var replacement = ( text[ index ], end - index ) switch
            {
                ( '-', 2 ) => SourceDashes.EnDash,
                ( '-', 3 ) => SourceDashes.EmDash,
                ( '.', 3 ) => Ellipsis,
                _ => null
            };
            if ( replacement is not null )
            {
                yield return new( index, end - index, replacement );
            }
            index = end;
        }
    }

    /// <summary>
    /// Plain punctuation: every double quotation mark and guillemet becomes a straight double mark, every single one an apostrophe, an
    /// ellipsis three full stops and an en, em or figure dash or a horizontal bar a hyphen-minus.
    /// </summary>
    internal static IEnumerable<TypographyReplacement> PlainPunctuation( string text )
    {
        for ( var index = 0; index < text.Length; index ++ )
        {
            if ( PlainSpelling( text[ index ] ) is { } spelling )
            {
                yield return new( index, 1, spelling );
            }
        }
    }

    private static string? PlainSpelling( char character ) => character switch
    {
        '„' or '“' or '”' or '‟' or '«' or '»' => "\"",
        '‚' or '‘' or '’' or '‛' or '‹' or '›' => "'",
        '…' => "...",
        '–' or '—' or '‒' or '―' => SourceDashes.HyphenMinus,
        _ => null
    };

    private static Quotes QuoteCharacters( string language, QuoteConvention convention ) => convention == QuoteConvention.LanguageDefault
        ? LanguageQuotes( language ) ?? throw new InvalidDataException( ErrorText.SelectQuoteConvention )
        : Marks( convention );

    /// <summary>The quotation marks a language uses by default: English “…”, Serbian and German „…“, French «…»; null for any other language.</summary>
    internal static Quotes? LanguageQuotes( string language ) => LanguageTag.NormalizeOrNull( language )?.Split( '-' )[ 0 ] switch
    {
        "en" => Marks( QuoteConvention.English ),
        "sr" or "de" => Marks( QuoteConvention.LowHigh ),
        "fr" => Marks( QuoteConvention.Guillemets ),
        _ => null
    };

    private static Quotes Marks( QuoteConvention convention ) => convention switch
    {
        QuoteConvention.English => EnglishQuotes,
        QuoteConvention.LowHigh => LowHighQuotes,
        QuoteConvention.Guillemets => GuillemetQuotes,
        QuoteConvention.LanguageDefault => throw new InvalidDataException( ErrorText.SelectQuoteConvention ),
        _ => throw new InvalidDataException( ErrorText.SelectQuoteConvention )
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
