namespace Vipl.BookProof.ReviewEngine;

/// <summary>A run of projected text without a line end that only the projection has, and the break before it.</summary>
internal sealed record TextLine( int Start, string Text, GapBreak Before )
{
    /// <summary>The lines of a range. A range inside one line is that line.</summary>
    internal static ImmutableArray<TextLine> Of( TextProjection projection, int start, int length )
    {
        var ( from, end ) = Trim( projection.Text, start, length );
        var lines = ImmutableArray.CreateBuilder<TextLine>();
        var before = GapBreak.None;
        for ( var position = from; position < end; position ++ )
        {
            if ( !char.IsWhiteSpace( projection.Text[ position ] ) )
                continue;
            var gap = TextGap.At( projection, position );
            if ( gap.Break != GapBreak.None )
            {
                lines.Add( new( from, projection.Text[ from .. gap.Start ], before ) );
                ( from, before ) = ( gap.End, gap.Break );
            }

            position = gap.End;
        }

        if ( from < end )
        {
            lines.Add( new( from, projection.Text[ from .. end ], before ) );
        }

        return lines.ToImmutable();
    }

    /// <summary>The range without the white space at its ends.</summary>
    internal static ( int Start, int End ) Trim( string text, int start, int length )
    {
        var end = start + length;
        while ( end > start && char.IsWhiteSpace( text[ end - 1 ] ) )
        {
            end --;
        }

        while ( start < end && char.IsWhiteSpace( text[ start ] ) )
        {
            start ++;
        }

        return ( start, end );
    }
}
