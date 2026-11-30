using System.Text.RegularExpressions;

namespace BookProof.Core;

/// <summary>
/// Reports language-aware typography findings in the body text of XHTML sources without changing them: straight quotes and apostrophes,
/// three dots, a hyphen used as a dash, spaces before punctuation (and the narrow hard space French needs there) and doubled spaces.
/// Markup, comments, scripts, styles and preformatted text are never read as text.
/// </summary>
/// <summary>Immutable document sources and their reading order, captured for a proofing check.</summary>
public sealed record ProofingSources( IReadOnlyDictionary<string, string> Sources, ImmutableArray<string> Order );

public static partial class TypographyCheck
{
    private const char NarrowHardSpace = ' ';
    private static readonly HashSet<string> SkippedElements = new( [ HtmlTags.Script, HtmlTags.Style, "pre", "code" ], StringComparer.Ordinal );

    [ GeneratedRegex( @"(?<=\w)'(?=\w)|""|\.\.\.| - |[  ]+(?=[,.;:!?])|(?<=\w)(?=[;:!?])|(?<=\S)  +(?=\S)" ) ]
    private static partial Regex Candidates();

    /// <summary>The revision's document sources, drafts included, in reading order; safe to check away from the UI thread.</summary>
    public static ProofingSources Capture( EditingSession session )
    {
        var book = session.Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        return new( session.CaptureRevisionSources(), [ .. book.Documents.Select( document => document.Path ) ] );
    }

    public static ImmutableArray<ProofingFinding> Run( ProofingSources revision, CancellationToken ct = default ) => Run( revision.Sources, revision.Order, ct );

    /// <summary>The findings of every source in <paramref name="order"/>, in reading order.</summary>
    public static ImmutableArray<ProofingFinding> Run( IReadOnlyDictionary<string, string> sources, IEnumerable<string> order, CancellationToken ct = default ) =>
        [ .. order.Where( sources.ContainsKey ).SelectMany( path => Check( path, sources[ path ], ct ) ) ];

    public static IEnumerable<ProofingFinding> Check( string path, string source, CancellationToken ct = default )
    {
        SourceElement[] elements;
        try
        {
            elements = [ .. SourceXml.Read( source, ct ) ];
        }
        catch ( System.Xml.XmlException )
        {
            yield break;
        }

        var hash = ProofingFinding.Hash( source );
        foreach ( var ( start, end, language ) in TextRuns( source, elements ) )
        {
            ct.ThrowIfCancellationRequested();
            var text = source[ start .. end ];
            foreach ( Match match in Candidates().Matches( text ) )
            {
                if ( Suggest( text, match, language ) is not { } finding )
                    continue;
                yield return new( path, start + match.Index, match.Length, finding.Rule, match.Value, finding.Suggestion, language, hash );
            }
        }
    }

    private static ( ProofingRule Rule, string Suggestion )? Suggest( string text, Match match, string language )
    {
        var french = language.StartsWith( "fr", StringComparison.OrdinalIgnoreCase );
        var value = match.Value;
        switch ( value )
        {
            case "\"":
                var opening = match.Index == 0 || char.IsWhiteSpace( text[ match.Index - 1 ] ) || text[ match.Index - 1 ] is '(' or '[' or '—' or '–';
                return ( ProofingRule.StraightDoubleQuote, Quote( language, opening ) );
            case "'":
                return ( ProofingRule.StraightApostrophe, "’" );
            case "...":
                return ( ProofingRule.ThreeDots, "…" );
            case " - ":
                return ( ProofingRule.HyphenAsDash, " – " );
        }

        if ( value.Length == 0 )
            return french ? ( ProofingRule.MissingHardSpace, NarrowHardSpace.ToString() ) : null;
        var next = match.Index + match.Length < text.Length ? text[ match.Index + match.Length ] : '\0';
        if ( value.All( character => character is ' ' or ' ' ) && next is ',' or '.' or ';' or ':' or '!' or '?' )
        {
            if ( french && next is ';' or ':' or '!' or '?' )
                return ( ProofingRule.MissingHardSpace, NarrowHardSpace.ToString() );
            return ( ProofingRule.SpaceBeforePunctuation, "" );
        }

        return value.Trim( ' ' ).Length == 0 ? ( ProofingRule.DoubleSpace, " " ) : null;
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
