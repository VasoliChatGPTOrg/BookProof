using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

public sealed record NavigationDocument( string Path, string Source, bool InSpine );

public sealed record NavigationInput( string Name, ImmutableArray<NavigationDocument> Documents, ImmutableDictionary<string, ImmutableArray<byte>> Resources )
{
    public NavigationInput( string name, IReadOnlyList<NavigationDocument> documents, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
        : this( name, [ .. documents ], resources.ToImmutableDictionary( StringComparer.Ordinal ) )
    {
    }

    public static NavigationInput Capture( Book book, IEnumerable<SourceBuffer> buffers )
    {
        var drafts = buffers.ToDictionary( b => b.Path, b => b.ValidPreview, StringComparer.Ordinal );
        return new( book.Name,
            [ .. book.AllDocuments.Select( document => new NavigationDocument( document.Path, drafts.GetValueOrDefault( document.Path ) ?? document.Serialize(), book.Documents.Contains( document ) ) ) ],
            book.Resources.Snapshot() );
    }
}

/// <summary>How a navigation target was resolved.</summary>
public enum NavigationMatch
{
    MatchedText, NearestTextBoundary, SourceLocation
}

public sealed record NavigationTarget( DocumentLocation Location, bool Approximate, NavigationMatch Match );

public sealed record NavigationRange( DocumentLocation Start, DocumentLocation End, bool Truncated );

public sealed record PrintedSourcePage( string Key, string Label, string Document, int? SourceOffset );

/// <summary>A disposable navigation-only snapshot; it never applies drafts or changes either book.</summary>
public sealed partial class NavigationMap : IDisposable
{
    private sealed class Source : IDisposable
    {
        public Book Book { get; }
        public Dictionary<string, DesignDocument> Models { get; } = [];
        public TextProjection Projection { get; set; } = null!;

        /// <summary>Where the pages of the scanned PDF's text layer fall in this book, when the PDF has text.</summary>
        public PdfTextAlignment? PdfAlignment { get; set; }

        public Source( NavigationInput input, CancellationToken ct )
        {
            Book = new()
            {
                Name = input.Name
            };
            foreach ( var pair in input.Resources )
            {
                Book.Resources[ pair.Key ] = pair.Value;
            }

            try
            {
                foreach ( var document in input.Documents )
                {
                    ct.ThrowIfCancellationRequested();
                    var model = new DesignDocument( document.Source, Book, document.Path );
                    Models[ document.Path ] = model;
                    var content = new ContentDocument
                    {
                        Path = document.Path,
                        OriginalHtml = document.Source,
                        Dom = model.Document
                    };
                    Book.AddParsedDocument( content, document.InSpine );
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach ( var model in Models.Values )
            {
                model.Dispose();
            }

            Models.Clear();
        }
    }

    private readonly Source? _before, _after;

    public Comparison? Comparison { get; }
    public IReadOnlyList<PageMarker> OriginalPages { get; }

    /// <param name="before">The original book's documents and resources, or null when only the revision is mapped.</param>
    /// <param name="after">The revision's documents and resources, or null when only the original is mapped.</param>
    /// <param name="pdf">The scanned PDF's text layer; with text, each book is aligned to its physical pages by matched words.</param>
    /// <param name="ct">Stops building the map; the models built so far are disposed.</param>
    public NavigationMap( NavigationInput? before, NavigationInput? after, PdfTextLayer? pdf = null, CancellationToken ct = default )
    {
        try
        {
            if ( before is not null )
            {
                _before = new( before, ct );
            }

            if ( after is not null )
            {
                _after = new( after, ct );
            }

            var options = new CompareOptions( Scope: TextScope.All );
            if ( _before is not null && _after is not null )
            {
                Comparison = ComparisonEngine.Compare( _before.Book, _after.Book, options, ct );
            }

            if ( _before is not null )
            {
                _before.Projection = Comparison?.Before ?? TextProjection.Build( _before.Book, options, ct );
            }
            if ( _after is not null )
            {
                _after.Projection = Comparison?.After ?? TextProjection.Build( _after.Book, options, ct );
            }

            // Notes can inherit page markers at another projection offset.
            OriginalPages = _before?.Projection.Pages.DistinctBy( page => ( page.Key, page.Order ) ).ToImmutableArray() ?? [];
            if ( pdf is { HasText: true } )
            {
                foreach ( var source in new[] { _before, _after }.OfType<Source>() )
                {
                    source.PdfAlignment = PdfTextAlignment.Build( source.Projection, pdf, options, ct );
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private Source? For( BookSide side ) => side == BookSide.Original ? _before : _after;

    /// <summary>The source of the location's side and the rendered model of its document, if both are loaded.</summary>
    private ( Source Source, DesignDocument Model )? Loaded( DocumentLocation location ) =>
        For( location.Side ) is { } source && source.Models.TryGetValue( location.Path, out var model ) ? ( source, model ) : null;

    public PrintedSourcePage? SourcePageAt( DocumentLocation location )
    {
        if ( Loaded( location ) is not ( var source, var model ) )
            return null;
        if ( location.ElementId is { } id && model.Document.All.Count( e => e.Id == id ) != 1 )
            return null;
        var raw = model.SourceOffsetAtLocation( location );
        if ( raw is { } offset && model.Document.All.LastOrDefault( e => Semantics.IsPage( e ) && e.SourceReference?.Position.Index <= offset ) is { } page )
            return new( Semantics.Key( location.Path, page ), Semantics.PageLabel( page ), location.Path, page.SourceReference!.Position.Index );
        var projected = ProjectionOffset( location );
        var inherited = projected is null ? null : source.Projection.PageAt( projected.Value );
        return inherited is null ? null : new( inherited.Key, inherited.Label, inherited.Document, null );
    }

    /// <summary>The physical PDF page whose text matches the location, when the PDF has a text layer aligned to this book.</summary>
    public int? PdfPageAt( DocumentLocation location ) =>
        For( location.Side )?.PdfAlignment is { } alignment && ProjectionOffset( location ) is { } offset ? alignment.PageAt( offset ) : null;

    /// <summary>The book location where the text of a physical PDF page starts, when that page is located in the book.</summary>
    public NavigationTarget? FromPdfPage( int page, BookSide side ) =>
        For( side )?.PdfAlignment?.OffsetOf( page ) is { } offset ? LocationAt( side, offset ) : null;

    /// <summary>Whether the PDF's text layer is aligned to the book on this side.</summary>
    public bool HasPdfText( BookSide side ) => For( side )?.PdfAlignment is { LocatedPages: > 0 };

    public int? ProjectionOffset( DocumentLocation location )
    {
        if ( Loaded( location ) is not ( var source, var model ) )
            return null;
        var target = location.ElementId is { } id ? model.Document.All.Where( e => e.Id == id ).ToArray() : [];
        if ( target.Length > 1 || location.ElementId is not null && target.Length == 0 )
            return null;
        if ( target.FirstOrDefault() is { } marker && Semantics.IsPage( marker ) )
            return source.Projection.Pages.FirstOrDefault( p => p.Key == location.Path + "#" + marker.Id )?.Position;
        var element = target.FirstOrDefault() ?? ( location.BlockIndex is { } index && index >= 0 && index < model.Blocks.Count ? model.Blocks[ index ] : null );
        if ( element is null && location.SourceOffset is { } raw )
        {
            var semantic = model.LocationAtSource( location.Side, location.Path, raw );
            if ( semantic.BlockIndex is null )
                return null;
            return ProjectionOffset( semantic );
        }
        if ( element is null )
            return null;
        var offset = Math.Clamp( location.TextOffset, 0, element.TextContent.Length );
        var text = 0;
        int? nearest = null;
        var segments = source.Projection.Segments.Where( s => s.Document.Path == location.Path ).ToDictionary( s => s.Node );
        foreach ( var node in DesignDocument.TextNodes( element ) )
        {
            if ( segments.TryGetValue( node, out var segment ) )
            {
                if ( offset <= text + node.Data.Length )
                    return segment.Start + Math.Clamp( offset - text, 0, node.Data.Length );
                nearest = segment.Start + segment.Length;
            }
            text += node.Data.Length;
        }
        return nearest ?? NeighbourOffset( model, location, segments );
    }

    /// <summary>
    /// A block without compared text, such as a footnote shown where it stands, takes the end of the nearest earlier block that
    /// has compared text, or the start of the nearest later one, so a reader inside it still synchronizes.
    /// </summary>
    private static int? NeighbourOffset( DesignDocument model, DocumentLocation location, Dictionary<IText, TextSegment> segments )
    {
        if ( location.BlockIndex is not { } index || index < 0 || index >= model.Blocks.Count )
            return null;
        for ( var earlier = index - 1; earlier >= 0; earlier -- )
        {
            if ( DesignDocument.TextNodes( model.Blocks[ earlier ] ).LastOrDefault( segments.ContainsKey ) is { } last )
                return segments[ last ].Start + segments[ last ].Length;
        }

        for ( var later = index + 1; later < model.Blocks.Count; later ++ )
        {
            if ( DesignDocument.TextNodes( model.Blocks[ later ] ).FirstOrDefault( segments.ContainsKey ) is { } first )
                return segments[ first ].Start;
        }

        return null;
    }

    public NavigationTarget? LocationAt( BookSide side, int offset, bool approximate = false, bool preferPrevious = false )
    {
        var source = For( side );
        if ( source is null )
            return null;
        return LocationAtProjection( source.Projection, side, offset, approximate, preferPrevious );
    }

    private NavigationTarget? LocationAtProjection( TextProjection projection, BookSide side, int offset, bool approximate = false, bool preferPrevious = false )
    {
        var source = For( side );
        if ( source is null )
            return null;
        var segments = projection.Segments;
        var segment = ( preferPrevious ? segments.LastOrDefault( s => s.Start < offset && offset <= s.Start + s.Length ) : null )
            ?? segments.FirstOrDefault( s => s.Start <= offset && offset < s.Start + s.Length )
            ?? segments.FirstOrDefault( s => s.Start >= offset ) ?? ( segments is [ .., var last ] ? last : null );
        if ( segment is null || !source.Models.TryGetValue( segment.Document.Path, out var model ) )
            return null;
        var blocks = ReferenceEquals( segment.Document.Dom, model.Document )
            ? model.Blocks
            : DesignDocument.GetBlocks( segment.Document.Dom );
        var block = BlockOf( segment, blocks );
        if ( block is null )
        {
            // Text outside every Design block, such as loose text of a converted page, takes the nearest text in a block.
            var loose = IndexOf( segments, segment );
            var nearest = segments.Skip( loose + 1 ).Take( NearestBlockSegments ).Concat( segments.Take( loose ).Reverse().Take( NearestBlockSegments ) )
                .FirstOrDefault( candidate => candidate.Document == segment.Document && BlockOf( candidate, blocks ) is not null );
            if ( nearest is null )
                return null;
            ( segment, block, approximate ) = ( nearest, BlockOf( nearest, blocks )!, true );
            offset = nearest.Start;
        }
        var textOffset = 0;
        foreach ( var node in DesignDocument.TextNodes( block ) )
        {
            if ( node == segment.Node )
                break;
            textOffset += node.Data.Length;
        }
        textOffset += Math.Clamp( offset - segment.Start, 0, segment.Length );
        var index = Enumerable.Range( 0, blocks.Count ).First( i => blocks[ i ] == block );
        var id = string.IsNullOrEmpty( block.Id ) ? null : block.Id;
        if ( id is not null && segment.Document.Dom.All.Count( e => e.Id == id ) > 1 )
        {
            id = null;
        }

        var location = new DocumentLocation( side, segment.Document.Path, id, textOffset )
        {
            BlockIndex = index
        };
        location = location with
        {
            SourceOffset = model.SourceOffsetAtLocation( location, preferPrevious )
        };
        return new( location, approximate, approximate ? NavigationMatch.NearestTextBoundary : NavigationMatch.MatchedText );
    }

    /// <summary>How many text segments on each side of loose text are searched for text inside a Design block.</summary>
    private const int NearestBlockSegments = 64;

    private static IElement? BlockOf( TextSegment segment, IReadOnlyList<IElement> blocks )
    {
        var ancestors = segment.Node.Ancestors<IElement>().ToHashSet( ReferenceEqualityComparer.Instance );
        return blocks.FirstOrDefault( ancestors.Contains );
    }

    private static int IndexOf( IReadOnlyList<TextSegment> segments, TextSegment segment )
    {
        for ( var index = 0; index < segments.Count; index ++ )
        {
            if ( ReferenceEquals( segments[ index ], segment ) )
                return index;
        }

        return - 1;
    }

    public string? ProjectionText( BookSide side ) => For( side )?.Projection.Text;

    public NavigationRange? RangeAt( BookSide side, int offset, int length )
    {
        var source = For( side );
        if ( source is null )
            return null;
        return RangeAt( source.Projection, side, offset, length );
    }

    public NavigationRange? RangeAt( TextProjection projection, BookSide side, int offset, int length )
    {
        var start = LocationAtProjection( projection, side, offset )?.Location;
        if ( start is null )
            return null;
        var endOffset = Math.Clamp( ( long ) offset + Math.Max( 0, length ), 0, projection.Text.Length );
        var last = projection.Segments.LastOrDefault( s => s.Document.Path == start.Path && s.Start < endOffset && s.Start + s.Length >= offset );
        var clipped = last is null ? ( int ) endOffset : ( int ) Math.Min( endOffset, last.Start + last.Length );
        var end = length == 0 ? start : LocationAtProjection( projection, side, clipped, preferPrevious: true )?.Location;
        if ( end is null || end.Path != start.Path || end.SourceOffset < start.SourceOffset )
        {
            end = start;
        }

        return new( start, end, clipped < endOffset || end == start && length > 0 );
    }

    public NavigationTarget? Map( DocumentLocation location, BookSide target )
    {
        if ( location.Side == target )
        {
            var source = For( target );
            if ( source is null || !source.Models.TryGetValue( location.Path, out var model ) )
                return null;
            var raw = model.SourceOffsetAtLocation( location );
            return raw is null ? null : new( model.LocationAtSource( target, location.Path, raw.Value ), false, NavigationMatch.SourceLocation );
        }
        var offset = ProjectionOffset( location );
        if ( offset is null )
            return null;
        if ( Comparison is null )
            return null;
        var mapped = MapOffset( Comparison, location.Side, offset.Value );
        return mapped is { } result ? LocationAt( target, result.Offset, result.Approximate ) : null;
    }

    public PageMarker? PageFor( DocumentLocation location )
    {
        var original = location.Side == BookSide.Original ? location : Map( location, BookSide.Original )?.Location;
        var offset = original is null ? null : ProjectionOffset( original );
        return offset is null ? null : _before?.Projection.PageAt( offset.Value );
    }

    public PageMarker[] PrintedPagesOn( int physicalPage, PageMapping mapping ) =>
        OriginalPages.Where( marker => mapping.Resolve( marker, OriginalPages ) == physicalPage ).ToArray();

    public NavigationTarget? FromPdf( int physicalPage, PageMapping mapping, BookSide target ) =>
        PrintedPagesOn( physicalPage, mapping ) is [ var marker ] ? FromPrintedPage( marker, target ) : null;

    public NavigationTarget? FromPrintedPage( PageMarker marker, BookSide target )
    {
        var original = LocationAt( BookSide.Original, marker.Position );
        return target == BookSide.Original || original is null ? original : Map( original.Location, target );
    }

    public static ( int Offset, bool Approximate )? MapOffset( Comparison comparison, BookSide from, int offset )
    {
        var source = from == BookSide.Original ? comparison.Before : comparison.After;
        var target = from == BookSide.Original ? comparison.After : comparison.Before;
        var tokens = source.Tokens;
        if ( tokens.Count == 0 || target.Tokens.Count == 0 || comparison.Matches.Count == 0 )
            return null;
        var lo = 0;
        var hi = tokens.Count;
        while ( lo < hi )
        {
            var mid = ( lo + hi ) / 2;
            if ( tokens[ mid ].Start <= offset )
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }
        var tokenIndex = Math.Max( 0, lo - 1 );
        var runs = comparison.Matches;
        lo = 0;
        hi = runs.Count;
        int Start( TokenMatchRun run ) => from == BookSide.Original ? run.BeforeIndex : run.AfterIndex;
        int TargetStart( TokenMatchRun run ) => from == BookSide.Original ? run.AfterIndex : run.BeforeIndex;
        while ( lo < hi )
        {
            var mid = ( lo + hi ) / 2;
            if ( Start( runs[ mid ] ) <= tokenIndex )
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }
        var previous = lo - 1;
        if ( previous >= 0 && tokenIndex < Start( runs[ previous ] ) + runs[ previous ].Count )
        {
            var token = tokens[ tokenIndex ];
            var mapped = target.Tokens[ TargetStart( runs[ previous ] ) + tokenIndex - Start( runs[ previous ] ) ];
            var same = token.Value == mapped.Value;
            return ( mapped.Start + Math.Clamp( offset - token.Start, 0, mapped.Length ), !same || offset > token.End );
        }
        var before = previous >= 0 ? runs[ previous ] : null;
        var after = lo < runs.Count ? runs[ lo ] : null;
        var beforeToken = before is null ? null : tokens[ Start( before ) + before.Count - 1 ];
        var afterToken = after is null ? null : tokens[ Start( after ) ];
        if ( beforeToken is not null && ( afterToken is null || offset - beforeToken.End <= afterToken.Start - offset ) )
            return ( target.Tokens[ TargetStart( before! ) + before!.Count - 1 ].End, true );
        return after is null ? null : ( target.Tokens[ TargetStart( after ) ].Start, true );
    }

    public void Dispose()
    {
        _before?.Dispose();
        _after?.Dispose();
    }
}
