using System.Buffers;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Lexicon;

/// <summary>Identifies the same markup boundaries in a book's source and in a dictionary article without loading a document.</summary>
internal static partial class LexicalMarkup
{
    private const string CDataStart = "<![CDATA[", CDataEnd = "]]>";
    private static readonly SearchValues<char> TagNameEnd = SearchValues.Create( " \t\r\n/>" );

    internal readonly record struct Node( int Start, int End, bool Inline, Range? Literal = null );

    internal static IEnumerable<Node> Nodes( string source, bool allowComparisons = false )
    {
        var start = source.IndexOf( '<' );
        while ( start >= 0 )
        {
            // Dictionaries can contain literal comparisons such as "1 < 2" alongside HTML formatting.
            if ( allowComparisons && ( start + 1 == source.Length || char.IsWhiteSpace( source[ start + 1 ] ) || char.IsAsciiDigit( source[ start + 1 ] ) ) )
            {
                start = source.IndexOf( '<', start + 1 );
                continue;
            }
            var node = Read( source, start );
            yield return node;
            start = source.IndexOf( '<', node.End );
        }
    }

    private static Node Read( string source, int start )
    {
        if ( source.AsSpan( start ).StartsWith( CDataStart, StringComparison.Ordinal ) &&
            source.IndexOf( CDataEnd, start + CDataStart.Length, StringComparison.Ordinal ) is >= 0 and var literalEnd )
            return new( start, literalEnd + CDataEnd.Length, true, ( start + CDataStart.Length ) .. literalEnd );

        var hidden = CommentOrInstructionEnd( source, start );
        var end = hidden ?? MarkupEnd( source, start );
        var tag = source.AsSpan( start, end - start );
        if ( NonReadingTag().IsMatch( tag ) )
        {
            var name = tag[ 1 .. tag.IndexOfAny( TagNameEnd ) ];
            return new( start, tag.EndsWith( "/>" ) ? end : NonReadingEnd( source, end, name ), true );
        }
        var inline = hidden is not null || InlineFormattingTag().IsMatch( tag );
        return new( start, end, inline );
    }

    // Only the matching end tag outside an XML literal, comment or instruction resumes visible text.
    // A less-than operator in a script must not consume the real closing tag.
    private static int NonReadingEnd( string source, int position, ReadOnlySpan<char> name )
    {
        while ( source.IndexOf( '<', position ) is >= 0 and var start )
        {
            var markup = source.AsSpan( start );
            if ( markup.StartsWith( "</" ) && markup[ 2 .. ].StartsWith( name, StringComparison.OrdinalIgnoreCase ) )
            {
                var rest = markup[ ( 2 + name.Length ) .. ].TrimStart();
                if ( rest.StartsWith( ">" ) )
                    return source.Length - rest.Length + 1;
            }
            position = markup.StartsWith( CDataStart )
                ? EndAfter( source, start + CDataStart.Length, CDataEnd )
                : CommentOrInstructionEnd( source, start ) ?? start + 1;
        }
        return source.Length;
    }

    private static int MarkupEnd( string source, int start )
    {
        var documentType = source.AsSpan( start ).StartsWith( "<!DOCTYPE", StringComparison.OrdinalIgnoreCase );
        var internalSubset = false;
        var quote = '\0';
        for ( var position = start + 1; position < source.Length; position ++ )
        {
            switch ( source[ position ] )
            {
                case var closing when quote != '\0' && closing == quote:
                    quote = '\0';
                    break;
                case var opening when quote == '\0' && opening is '\'' or '"':
                    quote = opening;
                    break;
                case '[' when documentType && quote == '\0':
                    internalSubset = true;
                    break;
                case ']' when internalSubset && quote == '\0':
                    internalSubset = false;
                    break;
                case '<' when internalSubset && quote == '\0' && CommentOrInstructionEnd( source, position ) is { } nestedEnd:
                    position = nestedEnd - 1;
                    break;
                case '>' when quote == '\0' && !internalSubset:
                    return position + 1;
            }
        }
        return source.Length;
    }

    private static int? CommentOrInstructionEnd( string source, int start )
    {
        var markup = source.AsSpan( start );
        if ( markup.StartsWith( "<!--", StringComparison.Ordinal ) )
            return EndAfter( source, start + 4, "-->" );
        if ( markup.StartsWith( "<?", StringComparison.Ordinal ) )
            return EndAfter( source, start + 2, "?>" );
        return null;
    }

    // Formatting can split a word without adding whitespace. Blocks, breaks and reference markers remain separators.
    [ GeneratedRegex( @"^</?(?:[a-z_][a-z0-9_.-]*:)?(?:b|bdi|bdo|em|i|mark|s|small|span|strong|u)(?=[\s/>])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex InlineFormattingTag();

    [ GeneratedRegex( @"^<(?:[a-z_][a-z0-9_.-]*:)?(?:script|style)(?=[ \t\r\n/>])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex NonReadingTag();

    private static int EndAfter( string source, int start, string terminator )
    {
        var end = source.IndexOf( terminator, start, StringComparison.Ordinal );
        return end >= 0 ? end + terminator.Length : source.Length;
    }
}
