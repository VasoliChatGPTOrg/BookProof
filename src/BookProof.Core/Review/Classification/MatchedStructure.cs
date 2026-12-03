namespace Vipl.BookProof.Core;

/// <summary>Uses exact token matches, and never interprets a change of resource alone as a paragraph boundary.</summary>
internal sealed class MatchedStructure( Comparison comparison, CancellationToken ct )
{
    private readonly List<ComparisonObservation> _observations = [];
    private readonly HashSet<( ChangeEvidence Evidence, int Before, int After )> _seen = [];
    private readonly int[] _beforeBlocks = BlocksFor( comparison.Before, ct ), _afterBlocks = BlocksFor( comparison.After, ct );

    internal IEnumerable<ComparisonObservation> Read()
    {
        foreach ( var run in comparison.Matches )
        {
            ( ReadingBlock Before, ReadingBlock After )? previous = null;
            for ( var index = 0; index < run.Count; index ++ )
            {
                ct.ThrowIfCancellationRequested();
                var left = comparison.Before.Tokens[ run.BeforeIndex + index ];
                var right = comparison.After.Tokens[ run.AfterIndex + index ];
                if ( string.IsNullOrWhiteSpace( left.Value ) || string.IsNullOrWhiteSpace( right.Value ) )
                    continue;
                var before = Block( comparison.Before, _beforeBlocks[ run.BeforeIndex + index ] );
                var after = Block( comparison.After, _afterBlocks[ run.AfterIndex + index ] );
                if ( before is null || after is null )
                    continue;
                if ( before.Kind != after.Kind )
                {
                    Add( ChangeAspect.Semantic, ChangeEvidence.BlockRole, left, right, before, after );
                }

                if ( left.Value == right.Value )
                {
                    CompareMatchedOwners( left, right, before, after );
                }

                if ( previous is { } prior && prior.Before.Document == before.Document && prior.After.Document == after.Document &&
                    ( prior.Before.Index != before.Index ) != ( prior.After.Index != after.Index ) )
                {
                    // Matched text that crosses a paragraph break on one side only: the revision merged the original's
                    // paragraphs or split one of them.
                    Add( ChangeAspect.Paragraph, prior.Before.Index != before.Index ? ChangeEvidence.ParagraphMerged : ChangeEvidence.ParagraphSplit, left, right, before, after );
                }

                previous = ( before, after );
            }
        }

        return _observations;
    }

    private void CompareMatchedOwners( TextToken left, TextToken right, ReadingBlock before, ReadingBlock after )
    {
        if ( !comparison.Before.FormattingAt( left ).SetEquals( comparison.After.FormattingAt( right ) ) )
        {
            Add( ChangeAspect.Style, ChangeEvidence.InlineFormatting, left, right, before, after );
        }

        if ( !comparison.Before.DeclaredStylesAt( left ).SetEquals( comparison.After.DeclaredStylesAt( right ) ) )
        {
            Add( ChangeAspect.Style, ChangeEvidence.StyleDeclarations, left, right, before, after );
        }

        if ( !comparison.Before.SemanticsAt( left ).SetEquals( comparison.After.SemanticsAt( right ) ) )
        {
            Add( ChangeAspect.Semantic, ChangeEvidence.InlineSemantics, left, right, before, after );
        }
    }

    private void Add( ChangeAspect aspect, ChangeEvidence evidence, TextToken left, TextToken right, ReadingBlock before, ReadingBlock after )
    {
        if ( !_seen.Add( ( evidence, before.Index, after.Index ) ) )
            return;
        var excerpt = evidence == ChangeEvidence.BlockRole ? $"{before.Kind} → {after.Kind} · {left.Value}" : left.Value;
        _observations.Add( new( aspect,
            evidence,
            excerpt,
            comparison.Before.SourceAt( left.Start, BookSide.Original ),
            comparison.After.SourceAt( right.Start, BookSide.Revision ),
            evidence == ChangeEvidence.InlineSemantics ) );
    }

    private static ReadingBlock? Block( TextProjection projection, int index ) => index >= 0 ? projection.Blocks[ index ] : null;

    private static int[] BlocksFor( TextProjection projection, CancellationToken ct )
    {
        var result = new int[ projection.Tokens.Count ];
        var block = 0;
        for ( var token = 0; token < result.Length; token ++ )
        {
            ct.ThrowIfCancellationRequested();
            var position = projection.Tokens[ token ].Start;
            while ( block < projection.Blocks.Count && position > projection.Blocks[ block ].Start + projection.Blocks[ block ].Length )
            {
                block ++;
            }

            result[ token ] = block < projection.Blocks.Count && position >= projection.Blocks[ block ].Start ? block : - 1;
        }

        return result;
    }
}
