using Vipl.BookProof.TextComparison;

namespace Vipl.BookProof.DocumentNavigation;

/// <summary>A comparison as one of its two texts sees it. Words are named by their index in the tokens of a text.</summary>
internal readonly record struct ComparedSide( Comparison Comparison, BookSide Side )
{
    public TextProjection Own => Side == BookSide.Original ? Comparison.Before : Comparison.After;

    public TextProjection Other => Side == BookSide.Original ? Comparison.After : Comparison.Before;

    /// <summary>The last word of this text that begins at a position or before it, or - 1 before the first one.</summary>
    public int WordAt( double position ) => LastIndex( Own.Tokens, word => word.Start, position );

    /// <summary>The last matched word up to a word of this text and the first one after it, each with its counterpart.</summary>
    public ( ( int Own, int Other )? Before, ( int Own, int Other )? After ) Around( int word )
    {
        var runs = Comparison.Matches;
        var index = LastIndex( runs, FirstWord, word );
        ( int Own, int Other )? before = null;
        if ( index >= 0 )
        {
            var ( own, other ) = Beginning( runs[ index ] );
            var passed = Math.Min( word - own, runs[ index ].Count - 1 );
            before = ( own + passed, other + passed );
            if ( passed + 1 < runs[ index ].Count )
                return ( before, ( own + passed + 1, other + passed + 1 ) );
        }

        return ( before, index + 1 < runs.Count ? Beginning( runs[ index + 1 ] ) : null );
    }

    public int? CounterpartOf( int word ) => Around( word ).Before is { } matched && matched.Own == word ? matched.Other : null;

    /// <summary>The place in the other text when matched words lie on each other and everything between two of them is spread evenly.</summary>
    public double Spread( double place )
    {
        var ( before, after ) = Around( WordAt( place ) );
        ( double Own, double Other ) from = ( 0, 0 ), to = ( Own.Text.Length, Other.Text.Length );
        if ( before is { } earlier )
        {
            TextToken own = Own.Tokens[ earlier.Own ], other = Other.Tokens[ earlier.Other ];
            if ( place < own.End )
                return other.Start + ( place - own.Start ) / own.Length * other.Length;
            from = ( own.End, other.End );
        }

        if ( after is { } later )
        {
            to = ( Own.Tokens[ later.Own ].Start, Other.Tokens[ later.Other ].Start );
        }

        return to.Own > from.Own ? from.Other + ( place - from.Own ) / ( to.Own - from.Own ) * ( to.Other - from.Other ) : from.Other;
    }

    private int FirstWord( TokenMatchRun run ) => Side == BookSide.Original ? run.BeforeIndex : run.AfterIndex;

    private ( int Own, int Other ) Beginning( TokenMatchRun run ) => Side == BookSide.Original ? ( run.BeforeIndex, run.AfterIndex ) : ( run.AfterIndex, run.BeforeIndex );

    /// <summary>The last of ascending items whose start is not after a value, or - 1.</summary>
    private static int LastIndex<T>( IReadOnlyList<T> items, Func<T, int> start, double value )
    {
        var low = 0;
        var high = items.Count;
        while ( low < high )
        {
            var middle = ( low + high ) / 2;
            if ( start( items[ middle ] ) <= value )
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low - 1;
    }
}
