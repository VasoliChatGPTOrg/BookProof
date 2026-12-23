namespace Vipl.BookProof.Print;

/// <summary>A run of blocks of the book and the run of blocks of the printed copy it became; one of them can be empty.</summary>
internal readonly record struct PrintBlockRun( int Before, int BeforeCount, int After, int AfterCount )
{
    internal int BeforeEnd => Before + BeforeCount;

    internal int AfterEnd => After + AfterCount;
}

/// <summary>
/// Finds which blocks of the book became which blocks of the printed copy (#427). Preparing the copy joins, splits, marks up and
/// leaves out blocks but keeps their letters, so both sides are read together and cut wherever both stand between two blocks after
/// the same letters. Blocks without letters, and those whose letters differ after all, are paired by their likeness between two cuts.
/// </summary>
internal sealed class PrintBlockAlignment( ImmutableArray<PrintContentBlock> before, ImmutableArray<PrintContentBlock> after )
{
    /// <summary>How many blocks with letters, of both sides together, may be passed over to reach the next ones with the same letters.</summary>
    private const int SearchDepth = 32;

    /// <summary>The most pairs of blocks whose likeness is weighed at once; longer runs are paired in their order.</summary>
    private const int LikenessPairs = 1_000_000;

    /// <summary>What a pair of blocks of another element, a pair of which one block shows nothing, and a block without a partner count against a pairing.</summary>
    private const int OtherContent = 1, OtherElement = 3, OneShowsNothing = 1, Unpaired = 2;

    private readonly int[] _lettersBefore = WithLetters( before );
    private readonly int[] _lettersAfter = WithLetters( after );

    /// <summary>The runs in reading order; together they cover every block of both sides once.</summary>
    internal IEnumerable<PrintBlockRun> Runs( CancellationToken ct )
    {
        // Each document has one body, whatever stands in it directly.
        var last = new PrintBlockRun( 0, 0, 0, 0 );
        if ( before is [ { Name: HtmlTags.Body }, .. ] && after is [ { Name: HtmlTags.Body }, .. ] )
        {
            last = new( 0, 1, 0, 1 );
            yield return last;
        }

        while ( last.BeforeEnd < before.Length || last.AfterEnd < after.Length )
        {
            ct.ThrowIfCancellationRequested();
            var same = NextSame( last.BeforeEnd, last.AfterEnd );
            var between = same is { } next
                ? new( last.BeforeEnd, next.Before - last.BeforeEnd, last.AfterEnd, next.After - last.AfterEnd )
                : UpToNextLetters( last.BeforeEnd, last.AfterEnd );
            foreach ( var pair in ByLikeness( between ) )
            {
                yield return pair;
            }

            if ( same is { } run )
            {
                yield return run;
            }

            last = same ?? between;
        }
    }

    private static int[] WithLetters( ImmutableArray<PrintContentBlock> blocks ) => [ .. Enumerable.Range( 0, blocks.Length ).Where( index => blocks[ index ].Letters.Length > 0 ) ];

    /// <summary>The position in a list of block indexes of the first one at or behind a block.</summary>
    private static int FirstFrom( int[] indexes, int block )
    {
        var found = Array.BinarySearch( indexes, block );
        return found >= 0 ? found : ~ found;
    }

    /// <summary>The nearest blocks at or behind the given ones that have the same letters, passing over as few blocks with letters as possible.</summary>
    private PrintBlockRun? NextSame( int blockBefore, int blockAfter )
    {
        var firstBefore = FirstFrom( _lettersBefore, blockBefore );
        var firstAfter = FirstFrom( _lettersAfter, blockAfter );
        for ( var passed = 0; passed <= SearchDepth; passed ++ )
        {
            for ( var passedBefore = 0; passedBefore <= passed; passedBefore ++ )
            {
                var ( left, right ) = ( firstBefore + passedBefore, firstAfter + passed - passedBefore );
                if ( left < _lettersBefore.Length && right < _lettersAfter.Length && SameFrom( _lettersBefore[ left ], _lettersAfter[ right ] ) is { } run )
                    return run;
            }
        }

        return null;
    }

    /// <summary>The blocks from the given ones to the first place where both sides stand between two blocks after the same letters; null when the letters differ before.</summary>
    private PrintBlockRun? SameFrom( int blockBefore, int blockAfter )
    {
        var ( endBefore, endAfter ) = ( blockBefore + 1, blockAfter + 1 );
        ReadOnlySpan<char> left = before[ blockBefore ].Letters;
        ReadOnlySpan<char> right = after[ blockAfter ].Letters;
        while ( true )
        {
            var common = Math.Min( left.Length, right.Length );
            if ( !left[ .. common ].SequenceEqual( right[ .. common ] ) )
                return null;
            left = left[ common .. ];
            right = right[ common .. ];
            switch ( left.IsEmpty, right.IsEmpty )
            {
                case ( true, true ):
                    return new( blockBefore, endBefore - blockBefore, blockAfter, endAfter - blockAfter );
                case ( true, false ) when endBefore < before.Length:
                    left = before[ endBefore ++ ].Letters;
                    break;
                case ( false, true ) when endAfter < after.Length:
                    right = after[ endAfter ++ ].Letters;
                    break;
                default:
                    return null;
            }
        }
    }

    /// <summary>The blocks up to the next one with letters on each side, whose wording then changed; all that is left when a side has no more letters.</summary>
    private PrintBlockRun UpToNextLetters( int blockBefore, int blockAfter )
    {
        var nextBefore = FirstFrom( _lettersBefore, blockBefore );
        var nextAfter = FirstFrom( _lettersAfter, blockAfter );
        var ( endBefore, endAfter ) = nextBefore < _lettersBefore.Length && nextAfter < _lettersAfter.Length
            ? ( _lettersBefore[ nextBefore ] + 1, _lettersAfter[ nextAfter ] + 1 )
            : ( before.Length, after.Length );
        return new( blockBefore, endBefore - blockBefore, blockAfter, endAfter - blockAfter );
    }

    /// <summary>Pairs the blocks of a run so that the pairs are as alike as their order allows; a block without a partner was added or left out.</summary>
    private IEnumerable<PrintBlockRun> ByLikeness( PrintBlockRun run )
    {
        var weighs = run is { BeforeCount: > 0, AfterCount: > 0 } && ( long ) run.BeforeCount * run.AfterCount <= LikenessPairs;
        var costs = weighs ? Costs( run ) : null;
        var ( row, column ) = ( 0, 0 );
        while ( row < run.BeforeCount || column < run.AfterCount )
        {
            var both = row < run.BeforeCount && column < run.AfterCount;
            var ( left, right ) = ( run.Before + row, run.After + column );
            if ( both && ( costs is null || costs[ row, column ] == costs[ row + 1, column + 1 ] + Difference( before[ left ], after[ right ] ) ) )
            {
                yield return new( left, 1, right, 1 );
                row ++;
                column ++;
            }
            else if ( column == run.AfterCount || both && costs![ row, column ] == costs[ row + 1, column ] + Unpaired )
            {
                yield return new( left, 1, right, 0 );
                row ++;
            }
            else
            {
                yield return new( left, 0, right, 1 );
                column ++;
            }
        }
    }

    /// <summary>For every place in a run, what the best pairing of the blocks behind it counts.</summary>
    private int[ , ] Costs( PrintBlockRun run )
    {
        var costs = new int[ run.BeforeCount + 1, run.AfterCount + 1 ];
        for ( var row = run.BeforeCount; row >= 0; row -- )
        {
            for ( var column = run.AfterCount; column >= 0; column -- )
            {
                costs[ row, column ] = row == run.BeforeCount || column == run.AfterCount
                    ? Unpaired * ( run.BeforeCount - row + run.AfterCount - column )
                    : Math.Min( costs[ row + 1, column + 1 ] + Difference( before[ run.Before + row ], after[ run.After + column ] ),
                        Unpaired + Math.Min( costs[ row + 1, column ], costs[ row, column + 1 ] ) );
            }
        }

        return costs;
    }

    private static int Difference( PrintContentBlock left, PrintContentBlock right ) => left.Content == right.Content
        ? 0
        : ( left.Name == right.Name ? OtherContent : OtherElement ) + ( left.Shows == right.Shows ? 0 : OneShowsNothing );
}
