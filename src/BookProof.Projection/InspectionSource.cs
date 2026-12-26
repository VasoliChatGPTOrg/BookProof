using System.Text.Json.Serialization;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Projection;

/// <summary>A navigation range belongs to one exact committed source, never an edited draft.</summary>
public sealed record InspectionSource( BookSide Side, string Path, [ property: JsonIgnore ] string Text, int? Offset = null, int Length = 0, int Line = 1, int Column = 1 )
{
    public string Location => $"{Side} · {Path}" + ( Offset.HasValue ? $" · {Line}:{Column}" : " · resource" );

    /// <summary>Whether the book still holds the inspected text at this path.</summary>
    public bool IsCurrent( Book book ) => ( book.FindDocument( Path )?.Serialize() ?? ( book.Resources.TryGetValue( Path, out var bytes ) ? Book.Decode( bytes ) : null ) ) == Text;

    public override string ToString() => Location;
}

/// <summary>Maps inspected DOM elements to serialized source without relying on unique IDs.</summary>
public sealed class InspectionSourceIndex( Book book, BookSide side, CancellationToken cancellationToken = default )
{
    private readonly Dictionary<string, ( InspectionSource Resource, Dictionary<IElement, InspectionSource> Elements )> _documents = [];

    public InspectionSource? Resource( string path )
    {
        if ( book.FindDocument( path ) is { } doc )
            return Document( doc ).Resource;
        return book.Resources.TryGetValue( path, out var bytes ) ? new( side, path, Book.Decode( bytes ) ) : null;
    }

    public InspectionSource Element( ContentDocument doc, IElement element )
    {
        var indexed = Document( doc );
        return indexed.Elements.GetValueOrDefault( element ) ?? indexed.Resource;
    }

    public InspectionSource? Page( PageMarker page )
    {
        var doc = book.FindDocument( page.Document );
        if ( doc is null )
            return null;
        var matches = doc.Dom.All.Where( e => Semantics.IsPage( e ) && Semantics.Key( doc.Path, e ) == page.Key ).ToArray();
        // Duplicate marker identities are deliberately resource-level, not guessed by ID.
        return matches.Length == 1 ? Element( doc, matches[ 0 ] ) : Document( doc ).Resource;
    }

    private ( InspectionSource Resource, Dictionary<IElement, InspectionSource> Elements ) Document( ContentDocument doc )
    {
        if ( _documents.TryGetValue( doc.Path, out var cached ) )
            return cached;
        cancellationToken.ThrowIfCancellationRequested();
        var source = doc.Serialize();
        var resource = new InspectionSource( side, doc.Path, source );
        var locations = new Dictionary<IElement, InspectionSource>();
        using var parsed = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } ).ParseDocument( source );
        var original = doc.Dom.All.Where( e => !Injected( e ) ).ToArray();
        var reparsed = parsed.All.Where( e => !Injected( e ) ).ToArray();
        var originalOrder = original.Select( ( e, i ) => ( e, i ) ).ToDictionary( x => x.e, x => x.i );
        var parsedOrder = reparsed.Select( ( e, i ) => ( e, i ) ).ToDictionary( x => x.e, x => x.i );
        // HTML recovery or an unmatched serialized tree must never produce a fabricated exact range.
        if ( original.Length != reparsed.Length || !original.Zip( reparsed ).All( pair =>
            pair.First.LocalName == pair.Second.LocalName && pair.First.NamespaceUri == pair.Second.NamespaceUri &&
            ParentIndex( pair.First, originalOrder ) == ParentIndex( pair.Second, parsedOrder ) &&
            Attributes( pair.First ).SequenceEqual( Attributes( pair.Second ) ) ) )
            return _documents[ doc.Path ] = ( resource, locations );
        for ( var i = 0; i < original.Length; i ++ )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( reparsed[ i ].SourceReference?.Position is not { } position )
                continue;
            var offset = position.Index;
            if ( offset < 0 || offset >= source.Length || source[ offset ] != '<' )
                continue;
            locations[ original[ i ] ] = resource with
            {
                Offset = offset,
                Length = SourceXml.TagEnd( source, offset ) - offset,
                Line = position.Line,
                Column = position.Column
            };
        }
        return _documents[ doc.Path ] = ( resource, locations );
    }

    private static bool Injected( IElement element ) => element.HasAttribute( MarkupAttributes.DataBookproofInjected ) || element.Ancestors<IElement>().Any( e => e.HasAttribute( MarkupAttributes.DataBookproofInjected ) );

    private static int ParentIndex( IElement element, Dictionary<IElement, int> order ) => element.ParentElement is { } parent ? order.GetValueOrDefault( parent, - 1 ) : - 1;

    private static IEnumerable<string> Attributes( IElement element ) => element.Attributes
        .Where( a => !a.Name.StartsWith( MarkupAttributes.Xmlns, StringComparison.Ordinal ) && !( element.LocalName == HtmlTags.Meta && ( a.Name == MarkupAttributes.Charset || a.Name == MarkupAttributes.Content && element.HasAttribute( MarkupAttributes.HttpEquiv ) ) ) )
        .Select( a => a.Name + "=" + a.Value ).Order( StringComparer.Ordinal );
}
