using System.Xml;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Vipl.BookProof.DocumentModel.Localization;
using static Vipl.BookProof.BookModel.DocumentBlocks;

namespace Vipl.BookProof.DocumentModel;

/// <summary>Local XHTML editing surface. Text operations retain existing inline nodes and IDs.</summary>
public sealed partial class DesignDocument : IDisposable
{
    private readonly Dictionary<int, int> _sourceEnds;
    private readonly DesignXhtmlSource? _xhtml;
    private readonly string _source;
    private readonly HashSet<IElement> _injectedStylesheets = [];

    public IReadOnlyList<IElement> Blocks { get; }

    public IElement? Body => Document.Body;

    public IDocument Document { get; }

    public bool HasUnresolvedStylesheets { get; }

    public bool IsInjectedStylesheet( IElement element ) => _injectedStylesheets.Contains( element );

    public DesignDocument( string source, Book? book = null, string? path = null )
        : this( source, path, book?.Resources.Snapshot() )
    {
    }

    /// <summary>Builds a proof model from immutable resource inputs without changing a live book.</summary>
    public static DesignDocument WithResources( string source, string path, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
        => new( source, path, resources );

    private DesignDocument( string source, string? path, IReadOnlyDictionary<string, ImmutableArray<byte>>? resources )
    {
        _source = source;
        Document = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        }, BrowsingContext.New( CssEnvironment.Configuration ) ).ParseDocument( source );
        _sourceEnds = ReadSourceEnds( source, out _xhtml );
        Blocks = GetBlocks( Document );
        EstimateBlockEnds();
        if ( resources is null || path is null )
            return;
        foreach ( var resource in Book.LocalStylesheetPaths( Document, path ) )
        {
            if ( !resources.TryGetValue( resource, out var bytes ) )
                continue;
            var style = Document.CreateElement( HtmlTags.Style );
            style.SetAttribute( MarkupAttributes.DataBookproofInjected, resource );
            style.TextContent = Book.Decode( bytes );
            Document.Head?.AppendChild( style );
            _injectedStylesheets.Add( style );
        }
        HasUnresolvedStylesheets = Document.QuerySelectorAll( HtmlGrammar.StylesheetLinks ).Length != _injectedStylesheets.Count;
    }

    /// <summary>
    /// The source index of an element's start tag, or null for an element the HTML parser implied, such as the empty
    /// paragraph a stray end tag creates; AngleSharp reports a negative position for those.
    /// </summary>
    public static int? SourceStart( IElement element ) => element.SourceReference?.Position.Index is { } index and >= 0 ? index : null;

    /// <summary>
    /// Ends each block the XHTML reader did not measure at its end tag or, without one, where the next block in the source
    /// starts. Source order bounds the search because parser recovery may move elements away from their document order.
    /// </summary>
    private void EstimateBlockEnds()
    {
        int[] starts = [ .. Blocks.Select( SourceStart ).OfType<int>().Distinct().Order() ];
        foreach ( var block in Blocks )
        {
            if ( SourceStart( block ) is not { } opening || _sourceEnds.ContainsKey( opening ) )
                continue;
            var following = Array.BinarySearch( starts, opening ) + 1;
            var next = following < starts.Length ? starts[ following ] : _source.Length;
            var closing = _source.IndexOf( "</" + block.LocalName, opening, next - opening, StringComparison.OrdinalIgnoreCase );
            var end = closing < 0 ? next : _source.IndexOf( '>', closing ) + 1;
            _sourceEnds[ opening ] = Math.Clamp( Math.Min( end, next ), opening, _source.Length );
        }
    }

    public static IElement[] RequireBlocks( IReadOnlyList<IElement> blocks, IEnumerable<int> indices )
    {
        int[] selected = [ .. indices ];
        if ( selected.Length == 0 || selected.Any( index => index < 0 || index >= blocks.Count ) )
        {
            throw new InvalidDataException( DocumentModelErrors.TheSelectedParagraphNoLongerExists );
        }
        return [ .. selected.Distinct().Select( index => blocks[ index ] ) ];
    }

    /// <summary>One computed property of an element of a parsed document, or null when its style cannot be computed.</summary>
    public static string? ComputedValue( IElement element, string property ) => CssEnvironment.ComputedStyle( element )?.GetPropertyValue( property );

    public static IReadOnlyDictionary<string, string> Formatting( IElement element )
    {
        var css = CssEnvironment.ComputedStyle( element );
        return css?.ToDictionary( p => p.Name, p => p.Value, StringComparer.Ordinal ) ?? [];
    }

    /// <summary>Selected paragraph indices, excluding an empty endpoint at the next paragraph's start.</summary>
    public ImmutableArray<int> SelectedBlockIndices( DocumentSelection? selection, int fallback = - 1 )
    {
        if ( selection is null || selection.Anchor == selection.Active )
            return SingleBlock();
        if ( selection.Anchor.Side != selection.Active.Side || selection.Anchor.Path != selection.Active.Path )
            return [];
        if ( selection.Anchor.BlockIndex is { } anchor && selection.Active.BlockIndex is { } active )
        {
            var first = Math.Min( anchor, active );
            var last = Math.Max( anchor, active );
            if ( first < 0 || last >= Blocks.Count )
                return [];
            var finish = anchor > active ? selection.Anchor : selection.Active;
            if ( first < last && finish.TextOffset == 0 )
            {
                last --;
            }
            return [ .. Enumerable.Range( first, last - first + 1 ) ];
        }
        var anchorOffset = SourceOffsetAtLocation( selection.Anchor );
        var activeOffset = SourceOffsetAtLocation( selection.Active );
        if ( anchorOffset is not { } a || activeOffset is not { } b || a == b )
            return SingleBlock();
        var start = Math.Min( a, b );
        var end = Math.Max( a, b );
        return [ .. Blocks
            .Select( ( element, index ) => ( Element: element, Index: index ) )
            .Where( item => SourceStart( item.Element ) is { } opening && opening < end && ElementSourceEnd( item.Element, opening ) > start )
            .Select( item => item.Index ) ];

        ImmutableArray<int> SingleBlock() => fallback >= 0 && fallback < Blocks.Count ? [ fallback ] : [];
    }

    public string Source => _xhtml?.Source ?? ContentDocument.SerializeXhtml( Document, normalizeEncoding: false );

    /// <summary>The source that was read, with the text typed into it since. Marks of the reader are found in it, as they are in the draft.</summary>
    public string CurrentSource => _xhtml?.Source ?? _source;

    /// <summary>The range of an element in <see cref="CurrentSource"/>, from its start tag to its end, or null for one that the parser implied.</summary>
    public ( int Start, int End )? CurrentSourceRange( IElement element ) =>
        SourceStart( element ) is { } start && _sourceEnds.TryGetValue( start, out var end ) && end > start
            ? ( _xhtml?.CurrentOffset( start ) ?? start, _xhtml?.CurrentOffset( end ) ?? end )
            : null;

    /// <summary>The block that holds an offset of <see cref="CurrentSource"/> and the length of the block's text before that offset.</summary>
    public ( int Block, int TextOffset )? TextAtCurrentSource( int offset )
    {
        for ( var index = 0; index < Blocks.Count; index ++ )
        {
            if ( CurrentSourceRange( Blocks[ index ] ) is { } range && range.Start <= offset && offset < range.End )
                return ( index, Math.Min( RenderedLength( CurrentSource, range.Start, offset ), Blocks[ index ].TextContent.Length ) );
        }

        return null;
    }

    public int? BlockAtSourceOffset( int offset )
    {
        for ( var i = 0; i < Blocks.Count; i ++ )
        {
            if ( SourceStart( Blocks[ i ] ) is { } start && start <= offset && _sourceEnds.TryGetValue( start, out var end ) && offset < end )
                return i;
        }

        return null;
    }

    /// <summary>
    /// The first block that begins at or after a source offset: the text that a place between blocks, such as the start of a
    /// section's content, stands before. Null when no block follows.
    /// </summary>
    public int? BlockStartingFrom( int offset )
    {
        int? following = null;
        for ( var i = 0; i < Blocks.Count; i ++ )
        {
            if ( SourceStart( Blocks[ i ] ) is { } start && start >= offset && ( following is null || start < SourceStart( Blocks[ following.Value ] ) ) )
            {
                following = i;
            }
        }

        return following;
    }

    /// <summary>Whether the document was read from this source, so offsets in it are offsets in the document.</summary>
    public bool ReadFrom( string source ) => ReferenceEquals( _source, source ) || _source == source;

    public IElement? ElementAtSourceOffset( int offset ) => Document.All
        .Where( e => SourceStart( e ) is { } start && start <= offset && _sourceEnds.TryGetValue( start, out var end ) && offset < end )
        .OrderByDescending( SourceStart ).FirstOrDefault()
        ?? ( BlockAtSourceOffset( offset ) is { } block ? Blocks[ block ] : null );

    public int? BlockAtAnchor( string? elementId, int? sourceOffset )
    {
        if ( sourceOffset is { } offset && BlockAtSourceOffset( offset ) is { } sourceBlock )
            return sourceBlock;
        var target = string.IsNullOrEmpty( elementId ) ? null : Document.GetElementById( elementId );
        return BlockContaining( Blocks, target );
    }

    /// <summary>
    /// The block where a reader finds a place (#414): the first one when the place names nothing in the chapter, the one that holds the named element or offset, or
    /// the text that follows an anchor between two blocks. Null when the chapter has no such element, or no text.
    /// </summary>
    public int? ReadingBlock( DocumentLocation place )
    {
        if ( Blocks.Count == 0 )
            return null;
        if ( place is { BlockIndex: null, ElementId: null, SourceOffset: null } )
            return 0;
        if ( ( place.BlockIndex is { } known && known < Blocks.Count ? known : BlockAtAnchor( place.ElementId, place.SourceOffset ) ) is { } holder )
            return holder;
        var anchor = place.ElementId is { } id && Document.GetElementById( id ) is { } element ? SourceStart( element ) : place.SourceOffset;
        return anchor is { } offset ? BlockStartingFrom( offset ) ?? Blocks.Count - 1 : null;
    }

    public DocumentLocation LocationAtSource( BookSide side, string path, int sourceOffset )
    {
        var offset = Math.Clamp( sourceOffset, 0, _source.Length );
        if ( BlockAtSourceOffset( offset ) is not { } index )
        {
            return new( side, path )
            {
                SourceOffset = offset
            };
        }

        var block = Blocks[ index ];
        var start = block.SourceReference!.Position.Index;
        var textOffset = Math.Min( RenderedLength( _source, start, offset ), block.TextContent.Length );
        return new( side, path, string.IsNullOrEmpty( block.Id ) ? null : block.Id, textOffset )
        {
            SourceOffset = offset,
            BlockIndex = index
        };
    }

    public int? SourceOffsetAtLocation( DocumentLocation location, bool preferPrevious = false )
    {
        if ( !TryResolveElement( location, out var element ) )
            return null;
        if ( element is null || SourceStart( element ) is not { } start )
            return location.SourceOffset is { } raw ? Math.Clamp( raw, 0, _source.Length ) : null;
        var end = Math.Clamp( ElementSourceEnd( element, start ), start, _source.Length );
        if ( location.SourceOffset is { } existing && existing >= start && existing <= end && RenderedLength( _source, start, existing ) == location.TextOffset )
            return existing;
        return SourceOffsetForText( start, end, Math.Clamp( location.TextOffset, 0, element.TextContent.Length ), preferPrevious );
    }

    /// <summary>
    /// The element a location names: the block whose ID matches, the unique element with that ID, or the block alone when
    /// there is no ID. False when the ID is missing or ambiguous.
    /// </summary>
    private bool TryResolveElement( DocumentLocation location, out IElement? element )
    {
        var known = location.BlockIndex is { } candidate and >= 0 && candidate < Blocks.Count ? candidate : ( int? ) null;
        if ( string.IsNullOrEmpty( location.ElementId ) )
        {
            element = ( known ?? BlockAtAnchor( location.ElementId, null ) ) is { } block ? Blocks[ block ] : null;
            return true;
        }
        if ( known is { } index && Blocks[ index ].Id == location.ElementId )
        {
            element = Blocks[ index ];
            return true;
        }
        element = Document.All.Count( e => e.Id == location.ElementId ) > 1 ? null : Document.GetElementById( location.ElementId );
        return element is not null;
    }

    private int ElementSourceEnd( IElement element, int start )
    {
        if ( _sourceEnds.TryGetValue( start, out var end ) )
            return end;
        var closing = _source.IndexOf( "</" + element.LocalName, start, StringComparison.OrdinalIgnoreCase );
        return closing >= 0 ? _source.IndexOf( '>', closing ) + 1 : Blocks.Select( b => SourceStart( b ) ?? int.MaxValue ).FirstOrDefault( p => p > start, _source.Length );
    }

    private static int RenderedLength( string source, int start, int end )
    {
        using var prefix = new HtmlParser().ParseDocument( source[ start .. end ] );
        return prefix.Body?.TextContent.Length ?? 0;
    }

    public int TextOffsetInElement( int opening, int sourceOffset ) => RenderedLength( _source, opening,
        Math.Clamp( sourceOffset, opening, _sourceEnds.GetValueOrDefault( opening, _source.Length ) ) );

    public int SourceOffsetInElement( int opening, int textOffset, bool preferPrevious ) => SourceOffsetForText( opening,
        _sourceEnds.GetValueOrDefault( opening, _source.Length ), textOffset, preferPrevious );

    /// <summary>Walks element source counting rendered characters; markup and comments count nothing and entities count as decoded text.</summary>
    private int SourceOffsetForText( int start, int end, int wanted, bool preferPrevious )
    {
        var count = 0;
        var last = MarkupEnd( start, end );
        for ( var i = start; i < end; )
        {
            if ( preferPrevious && i >= last && count >= wanted )
                return i;
            if ( _source[ i ] == '<' )
            {
                i = MarkupEnd( i, end );
                continue;
            }
            if ( count >= wanted )
                return i;
            var ( length, characters ) = SourceText.TextUnitAt( _source, i, end );
            count += characters;
            i += length;
            last = i;
        }
        return last;
    }

    /// <summary>The position after the comment or tag at <paramref name="i"/>; quoted attribute values may contain '&gt;'.</summary>
    private int MarkupEnd( int i, int end )
    {
        if ( _source.AsSpan( i ).StartsWith( XmlSyntax.CommentStart ) )
        {
            var close = _source.IndexOf( XmlSyntax.CommentEnd, i + XmlSyntax.CommentStart.Length, StringComparison.Ordinal );
            return close < 0 ? end : close + XmlSyntax.CommentEnd.Length;
        }
        var quote = '\0';
        while ( i < end )
        {
            var c = _source[ i ++ ];
            if ( quote != '\0' )
            {
                quote = c == quote ? '\0' : quote;
            }
            else if ( c is '\'' or '"' )
            {
                quote = c;
            }
            else if ( c == '>' )
            {
                break;
            }
        }
        return i;
    }

    private static Dictionary<int, int> ReadSourceEnds( string source, out DesignXhtmlSource? xhtml )
    {
        xhtml = null;
        try
        {
            var elements = SourceXml.Read( source ).ToArray();
            if ( elements.LastOrDefault() is { Local: HtmlTags.Html, Namespace: XmlNamespaces.Xhtml, Depth: 0 } )
            {
                xhtml = new( source, elements );
            }
            return elements.ToDictionary( element => element.Start, element => element.End );
        }
        catch ( XmlException )
        {
            return [];
        }
    }

    public bool CanEditBlock( IElement element ) => _xhtml?.CanEdit( element ) != false;

    public int? CurrentSourceOffset( IElement element ) => SourceStart( element ) is { } offset ? _xhtml?.CurrentOffset( offset ) ?? offset : null;

    public void ReplaceBlockText( IElement element, string value, Func<IText, bool>? include = null )
    {
        var nodes = TextNodes( element ).Where( node => include?.Invoke( node ) != false ).ToArray();
        var original = string.Concat( nodes.Select( n => n.Data ) );
        var prefix = 0;
        while ( prefix < original.Length && prefix < value.Length && original[ prefix ] == value[ prefix ] )
        {
            prefix ++;
        }

        var suffix = 0;
        while ( suffix < original.Length - prefix && suffix < value.Length - prefix && original[ ^ ( suffix + 1 ) ] == value[ ^ ( suffix + 1 ) ] )
        {
            suffix ++;
        }

        var removed = original.Length - prefix - suffix;
        var inserted = value.Substring( prefix, value.Length - prefix - suffix );
        if ( removed == 0 && inserted.Length == 0 )
            return;
        if ( !CanEditBlock( element ) )
        {
            throw new BookOperationRefusedException( DocumentModelErrors.DesignMarkupRequiresCodeEditing );
        }
        if ( nodes.Length == 0 )
        {
            var text = Document.CreateTextNode( "" );
            SetText( text, value );
            element.AppendChild( text );
            return;
        }
        var offset = 0;
        var first = true;
        foreach ( var node in nodes )
        {
            var length = node.Data.Length;
            switch ( removed )
            {
                case 0 when first && offset <= prefix && prefix <= offset + length:
                    SetText( node, node.Data.Insert( prefix - offset, inserted ) );
                    first = false;
                    break;
                case > 0 when offset < prefix + removed && offset + length > prefix:
                    var start = Math.Max( 0, prefix - offset );
                    var end = Math.Min( length, prefix + removed - offset );
                    SetText( node, node.Data[ .. start ] + ( first ? inserted : "" ) + node.Data[ end .. ] );
                    first = false;
                    break;
            }
            offset += length;
        }

        return;

        void SetText( IText node, string text )
        {
            _xhtml?.SetText( element, node, text );
            node.Data = text;
        }
    }

    public void Dispose() => Document.Dispose();
}
