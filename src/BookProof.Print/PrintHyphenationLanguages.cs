using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using PeachDrawing.Text.Unicode;

namespace Vipl.BookProof.Print;

/// <summary>
/// Issue #588 (a diagnostic for a language without hyphenation patterns): the languages of a print's text that the
/// engine cannot hyphenate. The engine takes the closest of its pattern sets for the language of each element and breaks
/// no word where it has none, without saying so. Its hyphenator states no supported languages, so each language is judged
/// by its own words: one that breaks none of its long words has no patterns. The flow is only read.
/// </summary>
internal static partial class PrintHyphenationLanguages
{
    /// <summary>The shortest word probed: every pattern set breaks almost every word this long, and shorter words often have no break at all.</summary>
    private const int ShortestProbedWord = 8;

    /// <summary>The most words probed for one language before it is judged to have no patterns; the first word that breaks ends its probe.</summary>
    private const int MaximumProbedWordsPerLanguage = 64;

    /// <summary>
    /// The languages of the flow's body text, by the tags it states and in the order they first appear, none of
    /// whose long words the engine hyphenates. Text without a language and a language without a long word are not judged.
    /// </summary>
    internal static ImmutableArray<string> WithoutPatterns( string xhtml, CancellationToken cancellationToken )
    {
        using var document = new HtmlParser().ParseDocument( xhtml );
        if ( document.Body is not { } body )
            return [];

        var probes = new Dictionary<string, LanguageProbe>( StringComparer.OrdinalIgnoreCase );
        var order = new List<string>();
        var pending = new Stack<( INode Node, string? Language )>();
        pending.Push( ( body, Language( document.DocumentElement ) ) );
        while ( pending.TryPop( out var item ) )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( item.Node is IText text )
            {
                Probe( text.Data, item.Language, probes, order );
                continue;
            }

            if ( item.Node is IElement { LocalName: HtmlTags.Style or HtmlTags.Script or HtmlTags.Template } )
                continue;

            var language = item.Node is IElement element ? Language( element ) ?? item.Language : item.Language;
            for ( var child = item.Node.LastChild; child is not null; child = child.PreviousSibling )
            {
                pending.Push( ( child, language ) );
            }
        }

        return [ .. order.Where( tag => probes[ tag ] is { Probed: > 0, Breaks: false } ) ];
    }

    /// <summary>The language an element states for itself, by <c>lang</c> or <c>xml:lang</c>; null where it states none.</summary>
    private static string? Language( IElement element ) =>
        ( element.GetAttribute( MarkupAttributes.Lang ) ?? element.GetAttribute( MarkupAttributes.XmlLang ) ) is { Length: > 0 } tag ? tag.Trim() : null;

    /// <summary>Asks the engine's hyphenator to break the long words of one text in its language until one breaks or the probe of that language is spent.</summary>
    private static void Probe( string text, string? language, Dictionary<string, LanguageProbe> probes, List<string> order )
    {
        if ( string.IsNullOrEmpty( language ) )
            return;

        if ( !probes.TryGetValue( language, out var probe ) )
        {
            probe = new();
            probes.Add( language, probe );
            order.Add( language );
        }

        foreach ( Match word in Letters().Matches( text ) )
        {
            if ( probe.Breaks || probe.Probed >= MaximumProbedWordsPerLanguage )
                return;
            if ( word.Length < ShortestProbedWord )
                continue;

            probe.Probed ++;
            probe.Breaks = Hyphenator.FindBreakPoints( word.Value, language ).Count > 0;
        }
    }

    /// <summary>A run of letters: the hyphenator breaks only words made of letters alone.</summary>
    [ GeneratedRegex( @"\p{L}+" ) ]
    private static partial Regex Letters();

    /// <summary>How many long words of one language were probed, and whether one of them broke.</summary>
    private sealed class LanguageProbe
    {
        public int Probed { get; set; }

        public bool Breaks { get; set; }
    }
}
