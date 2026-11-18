using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace BookProof.Core;

public enum TextScope
{
    MainText, Footnotes, All
}

public sealed record CompareOptions( bool IgnoreWhitespace = true, bool IgnoreSoftHyphens = true, bool IncludeHidden = false, TextScope Scope = TextScope.MainText );

public sealed record TextStyle( bool Bold = false, bool Italic = false, bool Superscript = false, bool Subscript = false );

public sealed record TextSegment( IText Node, ContentDocument Document, int Start, int Length, TextStyle Style );

public sealed record ReadingBlock( int Index, string Document, string Kind, string Label, int Start, int Length );

public sealed record TextToken( string Value, string Key, int Start, int Length )
{
    public int End => Start + Length;
}

public sealed record InlineAnnotation( int Position, string Kind, string Label, string Key, string Detail );

public sealed partial class TextProjection
{
    public required Book Book { get; init; }
    public required string Text { get; init; }
    public required List<TextSegment> Segments { get; init; }
    public required List<ReadingBlock> Blocks { get; init; }
    public required List<PageMarker> Pages { get; init; }
    public required List<TextToken> Tokens { get; init; }
    public Dictionary<string, PageMarker?> ReferencePages { get; init; } = [];
    public Dictionary<string, int> ReferencePositions { get; init; } = [];
    public List<InlineAnnotation> Annotations { get; init; } = [];

    public PageMarker? PageAt( int position ) => Pages.LastOrDefault( p => p.Position <= position );

    public ReadingBlock? BlockAt( int position ) => Blocks.FirstOrDefault( b => position >= b.Start && position <= b.Start + b.Length ) ?? Blocks.LastOrDefault();

    public static TextProjection Build( Book book, CompareOptions options ) => new Builder( book, options ).Create();

    public static List<TextToken> Tokenize( string raw, CompareOptions options )
    {
        var clean = new StringBuilder( raw.Length );
        var map = new List<int>( raw.Length );
        for ( var i = 0; i < raw.Length; i ++ )
        {
            if ( !options.IgnoreSoftHyphens || raw[ i ] != '\u00ad' )
            {
                clean.Append( raw[ i ] );
                map.Add( i );
            }
        }

        var tokens = new List<TextToken>();
        var pattern = options.IgnoreWhitespace ? @"[\p{L}\p{M}\p{N}_]+|[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\s]" : @"[\p{L}\p{M}\p{N}_]+|\s+|[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\s]";
        foreach ( Match m in Regex.Matches( clean.ToString(), pattern ) )
        {
            var start = map[ m.Index ];
            var end = map[ m.Index + m.Length - 1 ] + 1;
            // Keep a supplementary scalar together; malformed legacy input retains its exact token instead of crashing normalization.
            var key = m.Value.Length == 1 && char.IsSurrogate( m.Value[ 0 ] ) ? m.Value : m.Value.Normalize( NormalizationForm.FormC );
            tokens.Add( new TextToken( raw[ start .. end ], key.Replace( "\r\n", "\n" ), start, end - start ) );
        }
        return tokens;
    }

    private static readonly TimeSpan TokenizationTimeout = TimeSpan.FromSeconds( 5 );
    private static readonly HashSet<string> BlockTags =
    [
"p",
"div",
"section",
"article",
"header",
"footer",
"h1",
"h2",
"h3",
"h4",
"h5",
"h6",
"blockquote",
"aside",
"li",
"dt",
"dd",
"pre",
"tr",
"figcaption",
"figure",
"nav"
    ];
}
