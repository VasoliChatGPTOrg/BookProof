using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>
/// One text node of an XHTML body: its text as a reader sees it, with character references decoded, and the source
/// offset where each character's unit begins, so a match maps back to exact source without splitting a reference.
/// </summary>
internal sealed class TransformTextNode
{
    private readonly int _start;

    /// <summary>The source offset of each character and, last, of the node's end; null when every character is one source unit.</summary>
    private readonly int[]? _offsets;

    internal string Text { get; }

    internal TransformTextNode( string text, int start, int[]? offsets )
    {
        Text = text;
        _start = start;
        _offsets = offsets;
    }

    /// <summary>The source offset where the character at <paramref name="index"/> begins; the text's length maps to the node's end.</summary>
    internal int SourceOffset( int index ) => _offsets?[ index ] ?? _start + index;

    /// <summary>Whether a match may begin or end at <paramref name="index"/>: not inside a surrogate pair or a decoded reference.</summary>
    internal bool IsCharacterBoundary( int index ) => !SourceText.SplitsSurrogate( Text, index )
        && ( index == 0 || index == Text.Length || SourceOffset( index ) != SourceOffset( index - 1 ) );
}

/// <summary>
/// Reads the text a transform rule may change: the text nodes inside an XHTML body, each on its own. Markup, comments,
/// CDATA sections, the head, script and style content, MathML and SVG content and the labels of page markers, note
/// references and back links are never read, so a rule cannot change a tag, an attribute, a formula or a structural
/// label, and no match crosses an element.
/// </summary>
internal static class TransformTextNodes
{
    internal static IEnumerable<TransformTextNode> Read( string source, CancellationToken ct )
    {
        foreach ( var run in SourceTextRuns.Scan( source, ct ) )
        {
            if ( run.End > run.Start && Readable( run ) )
            {
                yield return Decode( source, run.Start, run.End, ct );
            }
        }
    }

    private static bool Readable( SourceTextRun run ) =>
        run.Ancestors.Any( element => element.Local == HtmlTags.Body && element.Namespace == XmlNamespaces.Xhtml )
        && run.Ancestors.All( element => element.Namespace == XmlNamespaces.Xhtml && element.Local is not ( HtmlTags.Script or HtmlTags.Style ) && !element.IsSemanticReference );

    private static TransformTextNode Decode( string source, int start, int end, CancellationToken ct )
    {
        if ( source.AsSpan( start, end - start ).IndexOfAny( '&', '\r' ) < 0 )
            return new( source[ start .. end ], start, null );
        var text = new StringBuilder( end - start );
        var offsets = new List<int>( end - start + 1 );
        var offset = start;
        while ( offset < end )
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

            for ( var character = 0; character < unit.Characters; character ++ )
            {
                offsets.Add( offset );
            }

            offset += unit.Length;
        }

        offsets.Add( end );
        return new( text.ToString(), start, [ .. offsets ] );
    }
}
