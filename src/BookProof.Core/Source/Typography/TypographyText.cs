using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.Core;

/// <summary>Author-text groups with one source range per decoded UTF-16 character; inline markup counts nothing.</summary>
public sealed partial record TypographyText( string Text, ImmutableArray<SourceTextRange> Origins, string Language )
{
    /// <summary>Sentence punctuation and closing marks that may follow an address without belonging to it.</summary>
    private const string AddressTrailingPunctuation = ".,;:!?)]}'\"»“”’‘…";

    private sealed class Group( int block, string language )
    {
        internal int Block { get; } = block;
        internal string Language { get; } = language;
        internal int End { get; private set; }

        private readonly StringBuilder _text = new();
        private readonly ImmutableArray<SourceTextRange>.Builder _origins = ImmutableArray.CreateBuilder<SourceTextRange>();

        internal void Append( string source, int start, int end, CancellationToken ct )
        {
            Decode( source, start, end, _text, _origins, ct );
            End = end;
        }

        internal TypographyText Complete() => new( _text.ToString(), _origins.ToImmutable(), Language );
    }

    public static string? LanguageAt( string source, int anchor, int active, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        return SourceXml.At( elements, anchor, active )?.Effective;
    }

    /// <summary>Appends the decoded text of a source range without markup, with the source range behind every UTF-16 character.</summary>
    public static void Decode( string source, int start, int end, StringBuilder text, ImmutableArray<SourceTextRange>.Builder origins, CancellationToken ct )
    {
        for ( var offset = start; offset < end; )
        {
            ct.ThrowIfCancellationRequested();
            var unit = SourceCharacterUnits.At( source, offset, end );
            if ( unit.Decoded is { } decoded )
            {
                text.Append( decoded );
            }
            else
            {
                text.Append( source[ offset ] );
            }
            for ( var index = 0; index < unit.Characters; index ++ )
            {
                origins.Add( new( offset, unit.Length ) );
            }
            offset += unit.Length;
        }
    }

    /// <summary>Words of author text: runs of letters, combining marks, digits and underscores.</summary>
    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}_]+", RegexOptions.CultureInvariant ) ]
    public static partial Regex Words();

    /// <summary>
    /// Web addresses that start with a scheme, mailto: or www., and e-mail addresses. Each repetition is atomic or starts only where a run
    /// of address characters starts, so a long run without an address is scanned once.
    /// </summary>
    [ GeneratedRegex( @"\b(?:https?://|ftp://|mailto:|www\.)(?>[^\s<>""]+)|(?<![\p{L}\p{N}._%+-])(?>[\p{L}\p{N}._%+-]+)@[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase ) ]
    private static partial Regex AddressPattern();

    /// <summary>
    /// Checks the source and the selection before author text is read for a change. Malformed XHTML is refused with a localized message
    /// that names the line and column, so nothing changes.
    /// </summary>
    public static void CheckSelection( string source, int anchor, int active, CancellationToken ct )
    {
        try
        {
            SourceStructure.CheckRange( source, anchor, active, ct );
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TextChangeNeedsWellFormedXhtml, error.LineNumber, error.LinePosition ), error );
        }
    }

    public static IReadOnlyList<TypographyText> ReadSelection( string source, int anchor, int active, CancellationToken ct )
    {
        CheckSelection( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        return Read( source, start, end, "", ct );
    }

    public static IReadOnlyList<TypographyText> Read( string source, int start, int end, string language, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToArray();
        var groups = new List<Group>();
        Group? current = null;
        var runs = start == 0 && end == source.Length ? SourceTextRuns.Scan( source, ct ) : SourceTextRuns.Read( source, start, end, ct );
        foreach ( var run in runs.Where( run => run.Start < end && run.End > start ) )
        {
            if ( !run.Supported || run.Ancestors.Any( element => element.IsSemanticReference || HtmlGrammar.ComputerText.Contains( element.Local ) ||
                element.Local == HtmlTags.Preformatted ) )
            {
                current = null;
                continue;
            }
            var declared = run.Ancestors.LastOrDefault()?.Effective;
            var effective = declared is null ? language : LanguageTag.NormalizeOrNull( declared );
            if ( effective is null || language.Length > 0 && !MatchesLanguage( effective, language ) )
            {
                current = null;
                continue;
            }
            var block = run.Ancestors.LastOrDefault( element => HtmlGrammar.DesignBlocks.Contains( element.Local ) ||
                HtmlGrammar.ProjectionBlocks.Contains( element.Local ) || element.Local == HtmlTags.Body )?.Start;
            if ( block is null )
            {
                current = null;
                continue;
            }
            var first = Math.Max( start, run.Start );
            var last = Math.Min( end, run.End );
            var previousEnd = current?.End ?? 0;
            var barrier = current is not null && ( source.AsSpan( previousEnd, first - previousEnd ).Contains( XmlSyntax.CDataStart, StringComparison.Ordinal ) ||
                elements.Any( element => element.Start >= previousEnd && element.End <= first && Barrier( element ) ) );
            if ( current is null || current.Block != block || current.Language != effective || barrier )
            {
                current = new( block.Value, effective );
                groups.Add( current );
            }
            current.Append( source, first, last, ct );
        }
        return groups.Select( group => group.Complete() ).ToArray();
    }

    private static bool MatchesLanguage( string actual, string requested ) => actual.Equals( requested, StringComparison.OrdinalIgnoreCase ) ||
        actual.StartsWith( requested + "-", StringComparison.OrdinalIgnoreCase ) || requested.StartsWith( actual + "-", StringComparison.OrdinalIgnoreCase );

    private static bool Barrier( SourceElement element ) => !element.IsPageMarker &&
        ( element.IsNoteReference || element.IsNoteBacklink || element.Namespace != XmlNamespaces.Xhtml ||
            !HtmlGrammar.EditableInline.Contains( element.Local ) && element.Local is not ( HtmlTags.Anchor or HtmlTags.WordBreak ) );

    /// <summary>A finding for Text[offset..offset+length) that offers the first replacement and keeps the others as its alternatives.</summary>
    public ProofingDiagnostic Diagnostic( string path, string source, int offset, int length, string match, string evidence,
        IReadOnlyList<string> replacements, ProofingDiagnosticKind kind )
    {
        var ranges = Ranges( offset, length );
        var range = Span( offset, length );
        var offered = ranges.Length == 1 && replacements.Count > 0;
        var suggestion = offered
            ? new SourceCleanupChange( range.Offset, range.Length, source.Substring( range.Offset, range.Length ), replacements[ 0 ], evidence ) : null;
        return new( path, range, evidence, Language: Language, MatchText: match, Suggestion: suggestion, Kind: kind )
        {
            Alternatives = offered ? [ .. replacements.Skip( 1 ) ] : []
        };
    }

    /// <summary>The source range from the first to the last character of Text[start..start+length), with any markup between them.</summary>
    public SourceTextRange Span( int start, int length )
    {
        var ranges = Ranges( start, length );
        return new( ranges[ 0 ].Offset, ranges[ ^ 1 ].Offset + ranges[ ^ 1 ].Length - ranges[ 0 ].Offset );
    }

    /// <summary>Whether markup or a comment lies in the source between the characters at <paramref name="index"/> - 1 and <paramref name="index"/>.</summary>
    public bool Separated( int index ) => Origins[ index - 1 ].Offset + Origins[ index - 1 ].Length < Origins[ index ].Offset;

    /// <summary>The web and e-mail addresses in the text, without the sentence punctuation that may follow them.</summary>
    public List<( int Start, int End )> Addresses()
    {
        var addresses = new List<( int Start, int End )>();
        foreach ( Match match in AddressPattern().Matches( Text ) )
        {
            var end = match.Index + match.Length;
            while ( end > match.Index + 1 && AddressTrailingPunctuation.Contains( Text[ end - 1 ] ) )
            {
                end --;
            }
            addresses.Add( ( match.Index, end ) );
        }
        return addresses;
    }

    public static bool Overlaps( List<( int Start, int End )> ranges, int start, int end ) => ranges.Any( range => range.Start < end && start < range.End );

    public static bool IsCombiningMark( char character ) =>
        CharUnicodeInfo.GetUnicodeCategory( character ) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>
    /// The replacement <paramref name="spell"/> gives each grapheme of text[start..end), called with the grapheme's index and length, in
    /// text order; null when one grapheme has none, so the word stays whole.
    /// </summary>
    public static List<TypographyReplacement>? SpellGraphemes( string text, int start, int end, Func<int, int, string?> spell )
    {
        var graphemes = new List<TypographyReplacement>();
        for ( var index = start; index < end; )
        {
            var length = StringInfo.GetNextTextElementLength( text.AsSpan( index, end - index ) );
            if ( spell( index, length ) is not { } spelling )
                return null;
            graphemes.Add( new( index, length, spelling ) );
            index += length;
        }
        return graphemes;
    }

    public ImmutableArray<SourceTextRange> Ranges( int start, int length )
    {
        var result = ImmutableArray.CreateBuilder<SourceTextRange>();
        foreach ( var range in Origins.Skip( start ).Take( length ).Distinct() )
        {
            if ( result.Count > 0 && result[ ^ 1 ].Offset + result[ ^ 1 ].Length == range.Offset )
            {
                result[ ^ 1 ] = result[ ^ 1 ] with
                {
                    Length = result[ ^ 1 ].Length + range.Length
                };
            }
            else
            {
                result.Add( range );
            }
        }
        return result.ToImmutable();
    }
}
