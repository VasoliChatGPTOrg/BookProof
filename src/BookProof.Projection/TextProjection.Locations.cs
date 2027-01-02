namespace Vipl.BookProof.Projection;

/// <summary>Where a projected position lies: its document, its paragraph number there, the paragraph's source line and the page marker before it.</summary>
public sealed record TextLocation( string Document, int Paragraph, int? Line, string? Page );

public sealed partial class TextProjection
{
    private IReadOnlyDictionary<string, int>? _firstBlocks;
    private InspectionSourceIndex? _sourceLocations;

    /// <summary>The document, paragraph, source line and page of <paramref name="position"/>, or null in an empty projection.</summary>
    public TextLocation? LocationAt( int position )
    {
        if ( BlockAt( position ) is not { } block )
            return null;
        _firstBlocks ??= Blocks
            .GroupBy( candidate => candidate.Document, StringComparer.Ordinal )
            .ToDictionary( group => group.Key, group => group.Min( candidate => candidate.Index ), StringComparer.Ordinal );
        var line = SourceLine( block, position );
        return new( block.Document, block.Index - _firstBlocks[ block.Document ] + 1, line, PageAt( position )?.Label );
    }

    private int? SourceLine( ReadingBlock block, int position )
    {
        if ( SegmentAt( position ) is not { } segment || segment.Document.Path != block.Document )
            return null;
        for ( var element = segment.Node.ParentElement; element is not null; element = element.ParentElement )
        {
            if ( element.LocalName != block.Kind )
                continue;
            // The index maps the current serialized tree, including DOM edits, instead of stale parser references.
            _sourceLocations ??= new( Book, BookSide.Revision );
            var source = _sourceLocations.Element( segment.Document, element );
            return source.Offset is not null ? source.Line : null;
        }

        return null;
    }

    public InspectionSource? SourceAt( int position, BookSide side )
    {
        if ( SegmentAt( position ) is not { } segment || segment.Node.ParentElement is not { } element )
            return null;
        _sourceLocations ??= new( Book, BookSide.Revision );
        return _sourceLocations.Element( segment.Document, element ) with
        {
            Side = side
        };
    }

    public string? SourceDocumentAt( int position ) => TextAt( position )?.Document.Path;

    /// <summary>The text segment that holds <paramref name="position"/>, or the last one before it; segments are in projection order.</summary>
    private TextSegment? SegmentAt( int position )
    {
        var index = SegmentIndexAt( position );
        return index >= 0 ? Segments[ index ] : null;
    }

    /// <summary>The text segment with the character at <paramref name="position"/>, or null for a line end that only the projection has.</summary>
    public TextSegment? TextAt( int position ) => SegmentAt( position ) is { } segment && position < segment.Start + segment.Length ? segment : null;

    /// <summary>The parts of a range that the book's own text covers, in order, each inside one segment.</summary>
    public IEnumerable<( TextSegment Segment, int Start, int Length )> PartsIn( int start, int end )
    {
        for ( var index = Math.Max( 0, SegmentIndexAt( start ) ); index < Segments.Count && Segments[ index ].Start < end; index ++ )
        {
            var segment = Segments[ index ];
            var from = Math.Max( start, segment.Start );
            var to = Math.Min( end, segment.Start + segment.Length );
            if ( from < to )
            {
                yield return ( segment, from, to - from );
            }
        }
    }

    /// <summary>The index of the last block that begins at or before <paramref name="position"/>, or -1.</summary>
    internal int BlockIndexAt( int position ) => LastStartingAt( Blocks, block => block.Start, position );

    /// <summary>Whether the text at the position is the beginning of a heading.</summary>
    public bool BeginsHeading( int position ) => BlockIndexAt( position ) is >= 0 and var index && HtmlGrammar.Headings.Contains( Blocks[ index ].Kind ) &&
        string.IsNullOrWhiteSpace( Text[ Blocks[ index ].Start .. position ] );

    private int SegmentIndexAt( int position ) => LastStartingAt( Segments, segment => segment.Start, position );

    /// <summary>The index of the last item, in projection order, that begins at or before the position, or -1.</summary>
    private static int LastStartingAt<T>( IReadOnlyList<T> items, Func<T, int> start, int position )
    {
        var ( low, high ) = ( 0, items.Count - 1 );
        var found = - 1;
        while ( low <= high )
        {
            var middle = ( low + high ) / 2;
            if ( start( items[ middle ] ) <= position )
            {
                found = middle;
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
