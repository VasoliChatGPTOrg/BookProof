using Vipl.BookProof.Typography.Localization;
using System.Text.RegularExpressions;
using System.Xml;
using Vipl.BookProof.Markup;

namespace Vipl.BookProof.Proofing;

/// <summary>The typography rule a proofing finding breaks.</summary>
public enum TypographyFindingRule
{
    StraightDoubleQuote, StraightApostrophe, ThreeDots, HyphenAsDash, SpaceBeforePunctuation, MissingHardSpace, DoubleSpace
}

/// <summary>
/// Reports language-aware typography findings in the body text of XHTML sources without changing them: straight quotes and apostrophes,
/// three dots, a hyphen used as a dash, spaces before punctuation (and the narrow hard space French needs there) and doubled spaces.
/// Markup, comments, scripts, styles and preformatted text are never read as text. Each finding is a proposed source change that a
/// later, explicit replacement may apply.
/// </summary>
public static partial class TypographyCheck
{
    private const char NarrowHardSpace = '\u202F';
    private static readonly HashSet<string> SkippedElements = [ with( StringComparer.Ordinal ), HtmlTags.Script, HtmlTags.Style, "pre", "code" ];

    [ GeneratedRegex( @"(?<=\w)'(?=\w)|""|\.\.\.| - |[ \u00A0]+(?=[,.;:!?])|(?<=\w)(?=[;:!?])|(?<=\S)  +(?=\S)" ) ]
    private static partial Regex Candidates();

    /// <summary>The typography findings between <paramref name="anchor"/> and <paramref name="active"/>, as proposed changes in source order.</summary>
    public static IEnumerable<SourceCleanupChange> Check( string source, int anchor, int active, CancellationToken ct = default )
    {
        SourceElement[] elements;
        try
        {
            elements = [ .. SourceXml.Read( source, ct ) ];
        }
        catch ( XmlException )
        {
            yield break;
        }

        var ( first, last ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        foreach ( var ( start, end, language ) in TextRuns( source, elements ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( end <= first || start >= last )
                continue;
            var text = source[ start .. end ];
            foreach ( Match match in Candidates().Matches( text ) )
            {
                var offset = start + match.Index;
                if ( offset < first || offset + match.Length > last || Suggest( text, match, language ) is not { } finding )
                    continue;
                yield return new( offset, match.Length, match.Value, finding.Suggestion, RuleText( finding.Rule ) );
            }
        }
    }

    private static string RuleText( TypographyFindingRule rule ) => rule switch
    {
        TypographyFindingRule.StraightDoubleQuote => TypographyErrors.TypographyStraightQuote,
        TypographyFindingRule.StraightApostrophe => TypographyErrors.TypographyStraightApostrophe,
        TypographyFindingRule.ThreeDots => TypographyErrors.TypographyThreeDots,
        TypographyFindingRule.HyphenAsDash => TypographyErrors.TypographyHyphenAsDash,
        TypographyFindingRule.SpaceBeforePunctuation => ProofingText.TypographySpaceBeforePunctuation,
        TypographyFindingRule.MissingHardSpace => ProofingText.TypographyMissingHardSpace,
        _ => ProofingText.TypographyDoubleSpace
    };

    private static ( TypographyFindingRule Rule, string Suggestion )? Suggest( string text, Match match, string language )
    {
        var french = language.StartsWith( "fr", StringComparison.OrdinalIgnoreCase );
        var value = match.Value;
        switch ( value )
        {
            case "\"":
                var opening = match.Index == 0 || char.IsWhiteSpace( text[ match.Index - 1 ] ) || text[ match.Index - 1 ] is '(' or '[' or '—' or '–';
                return ( TypographyFindingRule.StraightDoubleQuote, Quote( language, opening ) );
            case "'":
                return ( TypographyFindingRule.StraightApostrophe, "’" );
            case "...":
                return ( TypographyFindingRule.ThreeDots, "…" );
            case " - ":
                return ( TypographyFindingRule.HyphenAsDash, " – " );
        }

        if ( value.Length == 0 )
            return french ? ( TypographyFindingRule.MissingHardSpace, NarrowHardSpace.ToString() ) : null;
        var next = match.Index + match.Length < text.Length ? text[ match.Index + match.Length ] : '\0';
        if ( !value.All( character => character is ' ' or ' ' ) || next is not ( ',' or '.' or ';' or ':' or '!' or '?' ) )
            return value.Trim( ' ' ).Length == 0 ? ( TypographyFindingRule.DoubleSpace, " " ) : null;
        if ( french && next is ';' or ':' or '!' or '?' )
            return ( TypographyFindingRule.MissingHardSpace, NarrowHardSpace.ToString() );
        return ( TypographyFindingRule.SpaceBeforePunctuation, "" );
    }

    /// <summary>The quotation mark the language uses: Serbian, Croatian, German and similar „…“, French «…», otherwise “…”.</summary>
    private static string Quote( string language, bool opening )
    {
        var primary = language.Split( '-' )[ 0 ].ToLowerInvariant();
        return primary switch
        {
            "sr" or "hr" or "bs" or "de" or "cs" or "sk" or "pl" or "bg" or "ru" => opening ? "„" : "“",
            "fr" => opening ? "« " : " »",
            _ => opening ? "“" : "”"
        };
    }

    /// <summary>The body text between markup, with the language in effect, skipping scripts, styles, code and preformatted text.</summary>
    private static IEnumerable<( int Start, int End, string Language )> TextRuns( string source, SourceElement[] elements )
    {
        var body = elements.FirstOrDefault( element => element.Local == HtmlTags.Body );
        if ( body is null || body.Empty )
        {
            yield break;
        }
        var index = body.OpenEnd;
        while ( index < body.CloseStart )
        {
            if ( source[ index ] == '<' )
            {
                var close = source.AsSpan( index ).StartsWith( "<!--" ) ? source.IndexOf( "-->", index, StringComparison.Ordinal ) + 2 : source.IndexOf( '>', index );
                index = close < 0 ? body.CloseStart : close + 1;
                continue;
            }

            var end = source.IndexOf( '<', index );
            end = end < 0 || end > body.CloseStart ? body.CloseStart : end;
            var owner = elements.Where( element => element.OpenEnd <= index && element.CloseStart >= end ).MaxBy( element => element.Depth );
            if ( owner is not null && !elements.Any( element => SkippedElements.Contains( element.Local ) && element.OpenEnd <= index && element.CloseStart >= end ) )
            {
                yield return ( index, end, owner.Effective ?? "" );
            }

            index = end;
        }
    }
}
