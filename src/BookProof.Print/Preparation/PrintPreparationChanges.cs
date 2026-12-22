namespace Vipl.BookProof.Print;

/// <summary>
/// Compares the documents of a book with the copy of them that is printed (#427, "before/after diff, source anchors"), block by block.
/// It only reads both; what it finds shows a reader what the rules, normalizations, heuristics and structure marks of the profile did.
/// </summary>
internal static class PrintPreparationChanges
{
    /// <summary>The differences in reading order; none where the profile changes nothing in the content documents.</summary>
    internal static ImmutableArray<PrintPreparationChange> Between( BookSnapshot book, PrintPreparationResult prepared, CancellationToken ct )
    {
        var changes = ImmutableArray.CreateBuilder<PrintPreparationChange>();
        foreach ( var path in prepared.Book.ReadingOrder.Distinct( StringComparer.Ordinal ) )
        {
            if ( KeepsBytes( book, prepared.Book, path ) || prepared.Book.DecodedResource( path ) is not { } after )
                continue;
            var before = book.DecodedResource( path );
            if ( before == after )
                continue;

            var copy = PrintContent.Read( after, path, ct );
            if ( before is null )
            {
                // Read in the encoding the profile states, the document is printed; as it declares itself, it is missing from the print.
                changes.Add( new( PrintPreparationChangeKind.Structure, [], [ WholeDocument( path, copy ) ] )
                {
                    Place = new( path, null )
                } );
                continue;
            }

            var original = PrintContent.Read( before, path, ct );
            if ( prepared.Reworded?.DecodedResource( path ) is { } reworded && reworded != before )
            {
                original = original.WithLettersOf( reworded == after ? copy : PrintContent.Read( reworded, path, ct ) );
            }

            changes.AddRange( Between( original.Blocks, copy.Blocks, ct ) );
        }

        return changes.ToImmutable();
    }

    private static bool KeepsBytes( BookSnapshot book, BookSnapshot copy, string path ) =>
        book.TryGetResource( path, out var stated ) && copy.TryGetResource( path, out var printed ) && stated == printed;

    private static PrintPreparedBlock WholeDocument( string path, PrintContent content ) =>
        new( new( path, null ), 0, "", string.Join( ' ', content.Blocks.Where( block => block.HasText ).Select( block => block.Text ) ) );

    private static IEnumerable<PrintPreparationChange> Between( ImmutableArray<PrintContentBlock> before, ImmutableArray<PrintContentBlock> after, CancellationToken ct )
    {
        // The pages know only blocks with text, so a change without any shows at the next one, or at the last one of the document.
        var places = new PrintPosition?[ after.Length + 1 ];
        places[ ^ 1 ] = after.LastOrDefault( block => block.HasText )?.Position;
        for ( var index = after.Length - 1; index >= 0; index -- )
        {
            places[ index ] = after[ index ].HasText ? after[ index ].Position : places[ index + 1 ];
        }

        foreach ( var run in new PrintBlockAlignment( before, after ).Runs( ct ) )
        {
            if ( Change( before.Slice( run.Before, run.BeforeCount ), after.Slice( run.After, run.AfterCount ) ) is { } change )
            {
                yield return change with
                {
                    Place = places[ run.After ]
                };
            }
        }
    }

    /// <summary>What became of the blocks of one run, or null for a block that stayed as it was.</summary>
    private static PrintPreparationChange? Change( ImmutableArray<PrintContentBlock> before, ImmutableArray<PrintContentBlock> after )
    {
        if ( before is not [ var left ] || after is not [ var right ] )
            return new( PrintPreparationChangeKind.Structure, [ .. before.Select( Described ) ], [ .. after.Select( Described ) ] );
        if ( left.Content == right.Content )
            return null;

        var kind = left.Name != right.Name || left.Images != right.Images ? PrintPreparationChangeKind.Structure
            : left.Text != right.Text ? PrintPreparationChangeKind.Text
            : PrintPreparationChangeKind.Style;
        var start = CommonLength( left.Tags, right.Tags );
        var end = CommonLength( left.Tags.Skip( start ).Reverse(), right.Tags.Skip( start ).Reverse() );
        return new( kind, [ Described( left, left.Tags[ start .. ^ end ] ) ], [ Described( right, right.Tags[ start .. ^ end ] ) ] );
    }

    private static int CommonLength( IEnumerable<string> left, IEnumerable<string> right ) => left.Zip( right ).TakeWhile( pair => pair.First == pair.Second ).Count();

    /// <summary>A block that was joined, split, added or left out: its text under its own start tag, or all its markup where it has no text.</summary>
    private static PrintPreparedBlock Described( PrintContentBlock block ) => Described( block, block.HasText ? block.Tags[ .. Math.Min( 1, block.Tags.Length ) ] : block.Tags );

    private static PrintPreparedBlock Described( PrintContentBlock block, ImmutableArray<string> tags ) => new( block.Position, block.SourceOffset, string.Concat( tags ), block.Text );
}
