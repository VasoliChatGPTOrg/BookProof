using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Xml;

namespace BookProof.Core;

/// <summary>Local XHTML editing surface. Text operations retain existing inline nodes and IDs.</summary>
public sealed class DesignDocument : IDisposable
{
    private readonly IDocument _document;
    private readonly Dictionary<int, int> _sourceEnds;
    private readonly string _source;

    public IReadOnlyList<IElement> Blocks { get; }

    internal IDocument Document => _document;

    public DesignDocument( string source, Book? book = null, string? path = null )
    {
        _source = source;
        _document = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        }, BrowsingContext.New( Configuration.Default.WithCss() ) ).ParseDocument( source );
        _sourceEnds = ReadSourceEnds( source );
        Blocks = GetBlocks( _document );
        var blockStarts = Blocks.Select( b => b.SourceReference?.Position.Index ?? source.Length ).ToArray();
        for ( var blockIndex = 0; blockIndex < Blocks.Count; blockIndex ++ )
        {
            var block = Blocks[ blockIndex ];
            if ( block.SourceReference?.Position.Index is { } opening && !_sourceEnds.ContainsKey( opening ) )
            {
                var next = blockIndex + 1 < blockStarts.Length ? blockStarts[ blockIndex + 1 ] : source.Length;
                var closing = source.IndexOf( "</" + block.LocalName, opening, Math.Max( 0, next - opening ), StringComparison.OrdinalIgnoreCase );
                var end = closing < 0 ? next : source.IndexOf( '>', closing ) + 1;
                _sourceEnds[ opening ] = Math.Clamp( Math.Min( end, next ), opening, source.Length );
            }
        }
        if ( book is not null && path is not null )
        {
            foreach ( var link in _document.QuerySelectorAll( HtmlGrammar.StylesheetLinks ) )
            {
                var href = link.GetAttribute( MarkupAttributes.Href )!;
                if ( Book.IsRemote( href ) )
                    continue;
                var resource = Book.ResolvePath( path, href );
                if ( !book.Resources.TryGetValue( resource, out var bytes ) )
                    continue;
                var style = _document.CreateElement( HtmlTags.Style );
                style.SetAttribute( MarkupAttributes.DataBookproofInjected, resource );
                style.TextContent = Book.Decode( bytes );
                _document.Head?.AppendChild( style );
            }
        }
    }

    internal static IReadOnlyList<IElement> GetBlocks( IDocument document ) => document.Body?.QuerySelectorAll( HtmlGrammar.DesignBlockSelector )
            .Where( e => !e.QuerySelectorAll( HtmlGrammar.DesignBlockSelector ).Any() )
            .Where( e => !e.Ancestors<IElement>().Any( a => HtmlGrammar.DesignExcludedContainers.Contains( a.LocalName ) || a.HasAttribute( MarkupAttributes.Hidden ) ) )
            .ToList() ?? [];

    public IReadOnlyDictionary<string, string> Formatting( IElement element )
    {
        var css = _document.DefaultView?.GetComputedStyle( element );
        return css?.ToDictionary( p => p.Name, p => p.Value, StringComparer.Ordinal ) ?? [];
    }

    public string Source
    {
        get
        {
            using var clone = ( IDocument ) _document.Clone( true );
            foreach ( var style in clone.QuerySelectorAll( HtmlGrammar.InjectedDecoration ) )
            {
                style.Remove();
            }

            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + clone.DocumentElement!.ToHtml( ContentDocument.Formatter );
        }
    }

    public int? BlockAtSourceOffset( int offset )
    {
        for ( var i = 0; i < Blocks.Count; i ++ )
        {
            if ( Blocks[ i ].SourceReference?.Position.Index is { } start && start <= offset && _sourceEnds.TryGetValue( start, out var end ) && offset < end )
                return i;
        }

        return null;
    }

    public IElement? ElementAtSourceOffset( int offset ) => _document.All
        .Where( e => e.SourceReference?.Position.Index is { } start && start <= offset && _sourceEnds.TryGetValue( start, out var end ) && offset < end )
        .OrderByDescending( e => e.SourceReference!.Position.Index ).FirstOrDefault()
        ?? ( BlockAtSourceOffset( offset ) is { } block ? Blocks[ block ] : null );

    public int? BlockAtAnchor( string? elementId, int? sourceOffset )
    {
        if ( sourceOffset is { } offset && BlockAtSourceOffset( offset ) is { } sourceBlock )
            return sourceBlock;
        var target = string.IsNullOrEmpty( elementId ) ? null : _document.GetElementById( elementId );
        if ( target is null )
            return null;
        for ( var i = 0; i < Blocks.Count; i ++ )
        {
            if ( Blocks[ i ] == target || target.Ancestors<IElement>().Contains( Blocks[ i ] ) || Blocks[ i ].Ancestors<IElement>().Contains( target ) )
                return i;
        }

        return null;
    }

    public DocumentLocation LocationAtSource( BookSide side, string path, int sourceOffset )
    {
        var offset = Math.Clamp( sourceOffset, 0, _source.Length );
        if ( BlockAtSourceOffset( offset ) is not { } index )
            return new( side, path )
            {
                SourceOffset = offset
            };
        var block = Blocks[ index ];
        var start = block.SourceReference!.Position.Index;
        using var prefix = new HtmlParser().ParseDocument( _source[ start .. offset ] );
        var textOffset = Math.Clamp( prefix.Body?.TextContent.Length ?? 0, 0, block.TextContent.Length );
        return new( side, path, string.IsNullOrEmpty( block.Id ) ? null : block.Id, textOffset )
        {
            SourceOffset = offset,
            BlockIndex = index
        };
    }

    public int? SourceOffsetAtLocation( DocumentLocation location, bool preferPrevious = false )
    {
        var target = string.IsNullOrEmpty( location.ElementId ) ? null : _document.GetElementById( location.ElementId );
        var index = location.BlockIndex is { } candidate && candidate >= 0 && candidate < Blocks.Count ? candidate : BlockAtAnchor( location.ElementId, null );
        if ( !string.IsNullOrEmpty( location.ElementId ) )
        {
            if ( location.BlockIndex is { } known && known >= 0 && known < Blocks.Count && Blocks[ known ].Id == location.ElementId )
            {
                target = Blocks[ known ];
            }
            else if ( _document.All.Count( e => e.Id == location.ElementId ) > 1 )
                return null;
            if ( target is null )
                return null;
        }
        var element = target ?? ( index is { } block ? Blocks[ block ] : null );
        if ( element?.SourceReference?.Position.Index is not { } start )
            return location.SourceOffset is { } raw ? Math.Clamp( raw, 0, _source.Length ) : null;
        if ( !_sourceEnds.TryGetValue( start, out var end ) )
        {
            var closing = _source.IndexOf( "</" + element.LocalName, start, StringComparison.OrdinalIgnoreCase );
            end = closing >= 0 ? _source.IndexOf( '>', closing ) + 1 : Blocks.Select( b => b.SourceReference?.Position.Index ?? int.MaxValue ).FirstOrDefault( p => p > start, _source.Length );
        }
        end = Math.Clamp( end, start, _source.Length );
        if ( location.SourceOffset is { } existing && existing >= start && existing <= end )
        {
            using var prefix = new HtmlParser().ParseDocument( _source[ start .. existing ] );
            if ( ( prefix.Body?.TextContent.Length ?? 0 ) == location.TextOffset )
                return existing;
        }
        var wanted = Math.Clamp( location.TextOffset, 0, element.TextContent.Length );
        var count = 0;
        var last = start;
        for ( var i = start; i < end; )
        {
            if ( preferPrevious && count > 0 && count >= wanted )
                return i;
            if ( _source[ i ] == '<' )
            {
                if ( _source.AsSpan( i ).StartsWith( "<!--" ) )
                {
                    var close = _source.IndexOf( "-->", i + 4, StringComparison.Ordinal );
                    i = close < 0 ? end : close + 3;
                    continue;
                }
                var quote = '\0';
                do
                {
                    var c = _source[ i ++ ];
                    if ( quote != '\0' )
                    {
                        if ( c == quote )
                        {
                            quote = '\0';
                        }
                    }
                    else if ( c is '\'' or '"' )
                    {
                        quote = c;
                    }
                    else if ( c == '>' )
                        break;
                } while ( i < end );
                continue;
            }
            if ( count >= wanted )
                return i;
            var length = 1;
            var characters = 1;
            if ( _source[ i ] == '&' )
            {
                var semicolon = _source.IndexOf( ';', i + 1, Math.Min( 40, end - i - 1 ) );
                if ( semicolon >= 0 )
                {
                    var entity = _source[ i .. ( semicolon + 1 ) ];
                    using var decoded = new HtmlParser().ParseDocument( entity );
                    var value = decoded.Body?.TextContent ?? entity;
                    if ( value != entity )
                    {
                        length = entity.Length;
                        characters = value.Length;
                    }
                }
            }
            else if ( _source[ i ] == '\r' && i + 1 < end && _source[ i + 1 ] == '\n' )
            {
                length = 2;
            }

            count += characters;
            i += length;
            last = i;
        }
        return last;
    }

    private static Dictionary<int, int> ReadSourceEnds( string source )
    {
        try
        {
            return SourceXml.Read( source ).ToDictionary( element => element.Start, element => element.End );
        }
        catch ( XmlException )
        {
            return [];
        }
    }

    public static IEnumerable<IText> TextNodes( INode node )
    {
        foreach ( var child in node.ChildNodes )
        {
            if ( child is IText text )
            {
                yield return text;
            }
            else
            {
                foreach ( var descendant in TextNodes( child ) )
                {
                    yield return descendant;
                }
            }
        }
    }

    public void ReplaceBlockText( IElement element, string value )
    {
        var nodes = TextNodes( element ).ToArray();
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
        if ( nodes.Length == 0 )
        {
            element.AppendChild( _document.CreateTextNode( value ) );
            return;
        }
        var offset = 0;
        var first = true;
        foreach ( var node in nodes )
        {
            var length = node.Data.Length;
            if ( removed == 0 && first && offset <= prefix && prefix <= offset + length )
            {
                node.Data = node.Data.Insert( prefix - offset, inserted );
                first = false;
            }
            else if ( removed > 0 && offset < prefix + removed && offset + length > prefix )
            {
                var start = Math.Max( 0, prefix - offset );
                var end = Math.Min( length, prefix + removed - offset );
                node.Data = node.Data[ .. start ] + ( first ? inserted : "" ) + node.Data[ end .. ];
                first = false;
            }
            offset += length;
        }
    }

    public void Dispose() => _document.Dispose();
}
