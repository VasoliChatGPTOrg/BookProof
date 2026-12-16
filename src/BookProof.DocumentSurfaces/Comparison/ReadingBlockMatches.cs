using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Pairs unique complete blocks with exact, reciprocal semantic boundaries.</summary>
public static class ReadingBlockMatches
{
    public static IReadOnlyList<( ReadingBlock Original, ReadingBlock Revision )> Find( Comparison comparison, CancellationToken ct = default )
    {
        var original = UniqueBlocks( comparison.Before, ct );
        var revision = UniqueBlocks( comparison.After, ct );
        var pairs = new List<( ReadingBlock, ReadingBlock )>();
        var lastRevisionStart = - 1;
        foreach ( var ( key, before ) in original.OrderBy( pair => pair.Value.Start ) )
        {
            ct.ThrowIfCancellationRequested();
            var text = key.Text.AsSpan().TrimStart();
            var start = key.Text.Length - text.Length;
            var end = start + text.TrimEnd().Length - 1;
            if ( !revision.TryGetValue( key, out var after ) || after.Start <= lastRevisionStart || end < start ||
                !Matches( comparison, before.Start + start, after.Start + start ) ||
                !Matches( comparison, before.Start + end, after.Start + end ) )
                continue;
            pairs.Add( ( before, after ) );
            lastRevisionStart = after.Start;
        }
        return pairs;
    }

    private static Dictionary<( string Kind, string Text ), ReadingBlock> UniqueBlocks( TextProjection projection, CancellationToken ct )
    {
        var blocks = new Dictionary<( string, string ), ReadingBlock>();
        var repeated = new HashSet<( string, string )>();
        foreach ( var block in projection.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            var key = ( block.Kind, projection.Text.Substring( block.Start, block.Length ) );
            if ( !blocks.TryAdd( key, block ) )
            {
                repeated.Add( key );
            }
        }
        foreach ( var key in repeated )
        {
            blocks.Remove( key );
        }
        return blocks;
    }

    private static bool Matches( Comparison comparison, int original, int revision ) =>
        NavigationMap.MapOffset( comparison, BookSide.Original, original ) is ( var mapped, false ) && mapped == revision &&
        NavigationMap.MapOffset( comparison, BookSide.Revision, revision ) is ( var back, false ) && back == original;
}
