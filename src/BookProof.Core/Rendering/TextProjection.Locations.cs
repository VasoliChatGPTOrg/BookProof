namespace BookProof.Core;

/// <summary>Where a projected position lies: its document, its paragraph number there, the paragraph's source line and the page marker before it.</summary>
public sealed record TextLocation( string Document, int Paragraph, int? Line, string? Page );

public sealed partial class TextProjection
{
    private IReadOnlyDictionary<string, int>? _firstBlocks;

    /// <summary>The document, paragraph, source line and page of <paramref name="position"/>, or null in an empty projection.</summary>
    public TextLocation? LocationAt( int position )
    {
        if ( BlockAt( position ) is not { } block )
            return null;
        _firstBlocks ??= Blocks
            .GroupBy( candidate => candidate.Document, StringComparer.Ordinal )
            .ToDictionary( group => group.Key, group => group.Min( candidate => candidate.Index ), StringComparer.Ordinal );
        var line = SegmentAt( position ) is { } segment && segment.Document.Path == block.Document ? segment.Node.ParentElement?.SourceReference?.Position.Line : null;
        return new( block.Document, block.Index - _firstBlocks[ block.Document ] + 1, line, PageAt( position )?.Label );
    }

    /// <summary>The text segment that holds <paramref name="position"/>, or the last one before it; segments are in projection order.</summary>
    private TextSegment? SegmentAt( int position )
    {
        var ( low, high ) = ( 0, Segments.Count - 1 );
        TextSegment? found = null;
        while ( low <= high )
        {
            var middle = ( low + high ) / 2;
            if ( Segments[ middle ].Start <= position )
            {
                found = Segments[ middle ];
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }
}
