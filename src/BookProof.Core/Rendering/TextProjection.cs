using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

public enum TextScope
{
    MainText, Footnotes, All
}

/// <summary>How finely a changed word run is reported: whole words, or the user-perceived characters (grapheme clusters) inside it.</summary>
public enum DiffGranularity
{
    Word, Character
}

public sealed record CompareOptions( bool IgnoreWhitespace = true, bool IgnoreSoftHyphens = true, bool IncludeHidden = false, TextScope Scope = TextScope.MainText,
    DiffGranularity Granularity = DiffGranularity.Word );

public sealed record TextStyle( bool Bold = false, bool Italic = false, bool Superscript = false, bool Subscript = false );

public sealed record TextSegment( IText Node, ContentDocument Document, int Start, int Length, TextStyle Style );

public sealed record ReadingBlock( int Index, string Document, string Kind, string Label, int Start, int Length );

public sealed record TextToken( string Value, string Key, int Start, int Length )
{
    public int End => Start + Length;
}

/// <summary>A page marker or footnote reference; Kind is an invariant identifier, not display text.</summary>
public sealed record InlineAnnotation( int Position, string Kind, string Label, string Key, string Detail )
{
    public const string PageKind = "Page";
    public const string FootnoteKind = "Footnote";
}

public sealed partial class TextProjection
{
    public required Book Book { get; init; }
    public required string Text { get; init; }
    public required IReadOnlyList<TextSegment> Segments { get; init; }
    public required IReadOnlyList<ReadingBlock> Blocks { get; init; }
    public required IReadOnlyList<PageMarker> Pages { get; init; }
    public required IReadOnlyList<TextToken> Tokens { get; init; }
    public IReadOnlyDictionary<string, PageMarker?> ReferencePages { get; private init; } = ImmutableDictionary<string, PageMarker?>.Empty;
    public IReadOnlyDictionary<string, int> ReferencePositions { get; private init; } = ImmutableDictionary<string, int>.Empty;
    public IReadOnlyList<InlineAnnotation> Annotations { get; private init; } = [];

    /// <summary>Where the running text ends; footnotes projected with it follow.</summary>
    public int MainTextLength { get; private init; }

    /// <summary>Words before the compared position in a context.</summary>
    private const int ContextTokens = 5;

    /// <summary>Stands for the compared position between the words before and after it.</summary>
    private const string ContextSeparator = " | ";

    /// <summary>
    /// The words just before and after a position, kept apart, so a marker or reference that moves within the same words has a
    /// different context.
    /// </summary>
    internal string ContextAt( int position )
    {
        var low = 0;
        var high = Tokens.Count;
        while ( low < high )
        {
            var middle = low + ( high - low ) / 2;
            if ( Tokens[ middle ].End <= position )
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        var start = Math.Max( 0, low - ContextTokens );
        return string.Join( " ", Tokens.Skip( start ).Take( low - start ).Select( token => token.Key ) ) + ContextSeparator
            + string.Join( " ", Tokens.Skip( low ).Take( ContextTokens ).Select( token => token.Key ) );
    }

    public PageMarker? PageAt( int position ) => Pages.LastOrDefault( p => p.Position <= position );

    public ReadingBlock? BlockAt( int position ) => Blocks.FirstOrDefault( b => position >= b.Start && position <= b.Start + b.Length ) ?? ( Blocks is [ .., var last ] ? last : null );

    public static TextProjection Build( Book book, CompareOptions options, CancellationToken cancellationToken = default )
        => new Builder( book, options, cancellationToken ).Create();

    private const string WordPattern = @"[\p{L}\p{M}\p{N}_]+";
    private const string ScalarOrPunctuation = @"[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\s]";
    private const int TokenizationTimeoutMilliseconds = 5000;
    private const char SoftHyphen = '\u00ad';

    [ GeneratedRegex( WordPattern + "|" + ScalarOrPunctuation, RegexOptions.CultureInvariant, TokenizationTimeoutMilliseconds ) ]
    private static partial Regex IgnoreWhitespaceTokens();

    [ GeneratedRegex( WordPattern + @"|\s+|" + ScalarOrPunctuation, RegexOptions.CultureInvariant, TokenizationTimeoutMilliseconds ) ]
    private static partial Regex KeepWhitespaceTokens();

    public static List<TextToken> Tokenize( string raw, CompareOptions options, CancellationToken cancellationToken = default )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ( searchable, offsets ) = options.IgnoreSoftHyphens && raw.Contains( SoftHyphen )
            ? WithoutSoftHyphens( raw, cancellationToken ) : ( raw, null );
        var pattern = options.IgnoreWhitespace ? IgnoreWhitespaceTokens() : KeepWhitespaceTokens();
        var tokens = new List<TextToken>();
        foreach ( Match match in pattern.Matches( searchable ) )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = offsets?[ match.Index ] ?? match.Index;
            var last = match.Index + match.Length - 1;
            var end = ( offsets?[ last ] ?? last ) + 1;
            var value = match.Value;
            var key = value.Length == 1 && char.IsSurrogate( value[ 0 ] ) ? value : value.Normalize( NormalizationForm.FormC );
            tokens.Add( new( raw[ start .. end ], key.Replace( "\r\n", "\n" ), start, end - start ) );
        }
        return tokens;
    }

    private static ( string Text, List<int> Offsets ) WithoutSoftHyphens( string raw, CancellationToken cancellationToken )
    {
        var text = new StringBuilder( raw.Length );
        var offsets = new List<int>( raw.Length );
        for ( var index = 0; index < raw.Length; index ++ )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( raw[ index ] == SoftHyphen )
                continue;
            text.Append( raw[ index ] );
            offsets.Add( index );
        }
        return ( text.ToString(), offsets );
    }
}
