using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using PeachDrawing.Text.Unicode;

namespace Vipl.BookProof.Print;

/// <summary>
/// Issue #588 (hyphenation diagnostics): the engine takes the closest pattern set for the language of each element.
/// The hyphenator does not expose pattern availability, so the diagnostic reports when it finds no breakpoints in a
/// bounded sample of distinct long words per language. The flow is only read.
/// </summary>
internal static class PrintHyphenationLanguages
{
    /// <summary>The shortest word probed: every pattern set breaks almost every word this long, and shorter words often have no break at all.</summary>
    private const int ShortestProbedWord = 8;

    /// <summary>The most distinct words probed for one language; the first word that breaks ends its probe.</summary>
    private const int MaximumProbedWordsPerLanguage = 64;
    private const string UndeterminedLanguage = "und";

    /// <summary>Keeps an explicitly unknown language from inheriting the enclosing language in the print engine.</summary>
    internal static void PreserveExplicitResets( IDocument document, CancellationToken cancellationToken )
    {
        foreach ( var element in document.All )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( Language( element ) == "" )
            {
                element.SetAttribute( MarkupAttributes.Lang, UndeterminedLanguage );
                element.SetAttribute( MarkupAttributes.XmlLang, UndeterminedLanguage );
            }
        }
    }

    /// <summary>
    /// The languages of the flow's body text, by the tags it states and in the order they first appear, none of
    /// whose long words the engine hyphenates, with the first source chapter that supplied a sample for each language.
    /// Also identifies the first chapter with untagged text or an undetermined language tag. A language without a long word is not probed.
    /// </summary>
    internal static ( string? UntaggedDocument, ImmutableArray<( string Language, string? DocumentPath )> WithoutBreakpoints ) Inspect(
        string xhtml, CancellationToken cancellationToken )
    {
        using var document = new HtmlParser().ParseDocument( xhtml );
        if ( document.Body is not { } body )
            return ( null, [] );

        var probes = new Dictionary<string, LanguageProbe>( StringComparer.OrdinalIgnoreCase );
        var order = new List<string>();
        var pending = new Stack<( INode Node, string? Language )>();
        string? untaggedDocument = null;
        pending.Push( ( body, Language( document.DocumentElement ) ) );
        while ( pending.TryPop( out var item ) )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( item.Node is IText text )
            {
                if ( item.Language is { Length: > 0 } tag &&
                    !tag.Equals( UndeterminedLanguage, StringComparison.OrdinalIgnoreCase ) &&
                    !tag.StartsWith( UndeterminedLanguage + "-", StringComparison.OrdinalIgnoreCase ) )
                {
                    Probe( text, tag, probes, order, cancellationToken );
                }
                else if ( untaggedDocument is null && !string.IsNullOrWhiteSpace( text.Data ) )
                {
                    untaggedDocument = SourcePath( text );
                }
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

        return ( untaggedDocument,
            [ .. order.Where( tag => probes[ tag ] is { Words.Count: > 0, Breaks: false } ).Select( tag => ( tag, probes[ tag ].DocumentPath ) ) ] );
    }

    /// <summary>The language an element states for itself, by <c>lang</c> or <c>xml:lang</c>; null where it states none.</summary>
    private static string? Language( IElement element ) =>
        ( element.GetAttribute( MarkupAttributes.Lang ) ?? element.GetAttribute( MarkupAttributes.XmlLang ) )?.Trim();

    /// <summary>Asks the engine's hyphenator to break the long words of one text in its language until one breaks or the probe of that language is spent.</summary>
    private static void Probe( IText text, string language, Dictionary<string, LanguageProbe> probes, List<string> order,
        CancellationToken cancellationToken )
    {
        if ( !probes.TryGetValue( language, out var probe ) )
        {
            probe = new();
            probes.Add( language, probe );
            order.Add( language );
        }

        if ( probe.Breaks || probe.Words.Count >= MaximumProbedWordsPerLanguage )
            return;

        foreach ( var candidate in LongWords( text.Data, cancellationToken ) )
        {
            if ( !probe.Words.Add( candidate ) )
                continue;

            probe.DocumentPath ??= SourcePath( text );
            probe.Breaks = Hyphenator.FindBreakPoints( candidate, language ).Count > 0;
            if ( probe.Breaks || probe.Words.Count >= MaximumProbedWordsPerLanguage )
                return;
        }
    }

    private static string? SourcePath( IText text ) =>
        text.ParentElement?.Closest( PrintFlow.BookDocuments )?.GetAttribute( PrintFlow.DocumentPathAttribute );

    /// <summary>Yields runs of letters measured in Unicode scalars, keeping UTF-16 offsets for the source slices.</summary>
    private static IEnumerable<string> LongWords( string text, CancellationToken cancellationToken )
    {
        var start = 0;
        var offset = 0;
        var letters = 0;
        foreach ( var rune in text.EnumerateRunes() )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( Rune.IsLetter( rune ) )
            {
                letters ++;
            }
            else
            {
                if ( letters >= ShortestProbedWord )
                {
                    yield return text[ start .. offset ];
                }
                start = offset + rune.Utf16SequenceLength;
                letters = 0;
            }

            offset += rune.Utf16SequenceLength;
        }

        if ( letters >= ShortestProbedWord )
        {
            yield return text[ start .. ];
        }
    }

    /// <summary>The long words tested in one language and whether one of them broke.</summary>
    private sealed class LanguageProbe
    {
        public HashSet<string> Words { get; } = new( StringComparer.OrdinalIgnoreCase );

        public string? DocumentPath { get; set; }

        public bool Breaks { get; set; }
    }
}
