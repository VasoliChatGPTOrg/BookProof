using System.Net;
using AngleSharp.Dom;
using Vipl.BookProof.DocumentModel.Localization;

namespace Vipl.BookProof.DocumentModel;

/// <summary>Maps rendered text to literal XHTML ranges without rewriting the surrounding XML.</summary>
internal sealed class DesignXhtmlSource( string source, IEnumerable<SourceElement> elements )
{
    private readonly record struct ElementRange( int OpenEnd, int CloseStart, int End, string? EmptyName );

    private sealed record TextRange( int Start, int Length, string Original, string? EmptyName = null )
    {
        internal string Encode( string value )
        {
            var text = XmlSyntax.EscapeText( value );
            return EmptyName is null ? text : $">{text}</{EmptyName}>";
        }
    }

    private sealed record BlockRanges( Dictionary<IText, TextRange> Text, TextRange Insertion );

    private readonly Dictionary<int, ElementRange> _elements = elements.ToDictionary( element => element.Start,
        element => new ElementRange( element.OpenEnd, element.CloseStart, element.End, element.Empty ? element.Name : null ) );
    private readonly Dictionary<IElement, BlockRanges?> _blocks = new( ReferenceEqualityComparer.Instance );
    private readonly SortedDictionary<( int Offset, bool Replaces ), ( int Length, string Text )> _edits = [];

    internal string Source => _edits.Count == 0 ? source : SourceText.Splice( source, _edits.Select( pair => ( pair.Key.Offset, pair.Value.Length, pair.Value.Text ) ) );

    internal bool CanEdit( IElement element ) => RangesFor( element ) is not null;

    internal int CurrentOffset( int original ) => original + _edits
        .TakeWhile( edit => edit.Key.Offset < original )
        .Sum( edit => edit.Value.Text.Length - edit.Value.Length );

    internal void SetText( IElement element, IText node, string value, int? insert = null )
    {
        var block = RangesFor( element ) ?? throw new BookOperationRefusedException( DocumentModelErrors.DesignMarkupRequiresCodeEditing );
        if ( !block.Text.TryGetValue( node, out var range ) )
        {
            range = insert is { } offset ? new TextRange( offset, 0, "" ) : block.Insertion;
            block.Text.Add( node, range );
        }
        var key = ( range.Start, range.Length > 0 );
        if ( value == range.Original )
        {
            _edits.Remove( key );
        }
        else
        {
            _edits[ key ] = ( range.Length, range.Encode( value ) );
        }
    }

    internal int EndOf( int original ) => _elements[ original ].End;

    internal void RemoveBreak( int original ) => _edits[ ( original, true ) ] = ( EndOf( original ) - original, "" );

    private BlockRanges? RangesFor( IElement element )
    {
        if ( _blocks.TryGetValue( element, out var ranges ) )
            return ranges;
        ranges = Map( element );
        _blocks.Add( element, ranges );
        return ranges;
    }

    private BlockRanges? Map( IElement element )
    {
        if ( element.SourceReference?.Position.Index is not { } opening || !_elements.TryGetValue( opening, out var bounds ) )
            return null;
        // Scripts and style sheets inside a block are not prose, so the block is edited in Code.
        if ( element.QuerySelectorAll( "*" ).Any( child => HtmlGrammar.DesignExcludedContainers.Contains( child.LocalName ) ) )
            return null;

        using var nodes = DocumentBlocks.TextNodes( element ).GetEnumerator();
        var ranges = new Dictionary<IText, TextRange>( ReferenceEqualityComparer.Instance );
        var offset = bounds.OpenEnd;
        while ( offset < bounds.CloseStart )
        {
            if ( source[ offset ] == '<' )
            {
                offset = SourceXml.TagEnd( source, offset );
                continue;
            }

            var end = source.IndexOf( '<', offset );
            if ( end < 0 || end > bounds.CloseStart )
                return null;
            var text = WebUtility.HtmlDecode( source[ offset .. end ].Replace( "\r\n", "\n", StringComparison.Ordinal ).Replace( '\r', '\n' ) );
            if ( !nodes.MoveNext() || nodes.Current.Data != text )
                return null;
            ranges.Add( nodes.Current, new( offset, end - offset, text ) );
            offset = end;
        }
        if ( nodes.MoveNext() )
            return null;

        var insertion = bounds.EmptyName is { } name ? new TextRange( bounds.OpenEnd - 2, 2, "", name ) : new( bounds.CloseStart, 0, "" );
        return new( ranges, insertion );
    }
}
