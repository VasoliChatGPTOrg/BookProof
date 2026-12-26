namespace Vipl.BookProof.Projection;

/// <summary>What divides the text before a gap from the text after it, besides white space.</summary>
public enum GapBreak
{
    None, Line, Block
}

/// <summary>
/// The white space around a position of a projection, from the character before it to the character after it. A projection also
/// writes line ends that no text of the book holds; they show as a break of a line or of a block.
/// </summary>
public readonly record struct TextGap( TextProjection Projection, int Start, int End )
{
    /// <summary>The segment with the last character before the gap, or null at the beginning of the text.</summary>
    public TextSegment? Left => Start == 0 ? null : Projection.TextAt( Start - 1 );

    /// <summary>The segment with the first character after the gap, or null at the end of the text.</summary>
    public TextSegment? Right => End == Projection.Text.Length ? null : Projection.TextAt( End );

    public bool Separates => End > Start;

    /// <summary>The white space of the book in the gap, without the line ends of the projection.</summary>
    public string Space
    {
        get
        {
            var text = Projection.Text;
            return string.Concat( Projection.PartsIn( Start, End ).Select( part => text.Substring( part.Start, part.Length ) ) );
        }
    }

    public GapBreak Break
    {
        get
        {
            if ( Start == 0 || End == Projection.Text.Length || Projection.BlockIndexAt( Start - 1 ) != Projection.BlockIndexAt( End ) )
                return GapBreak.Block;
            return Projection.PartsIn( Start, End ).Sum( part => part.Length ) < End - Start ? GapBreak.Line : GapBreak.None;
        }
    }

    public static TextGap At( TextProjection projection, int position )
    {
        var text = projection.Text;
        var start = position;
        while ( start > 0 && char.IsWhiteSpace( text[ start - 1 ] ) )
        {
            start --;
        }

        var end = position;
        while ( end < text.Length && char.IsWhiteSpace( text[ end ] ) )
        {
            end ++;
        }

        return new( projection, start, end );
    }
}
