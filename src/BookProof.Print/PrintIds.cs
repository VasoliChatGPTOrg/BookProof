using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>The IDs the flow uses: the authors' own and the ones it generates, which never repeat one of them.</summary>
internal sealed class PrintIds( IEnumerable<string> authorIds )
{
    private readonly HashSet<string> _used = [ with( StringComparer.Ordinal ), .. authorIds ];
    private int _next;

    internal string Next( string prefix )
    {
        string id;
        do
        {
            id = prefix + ( _next ++ ).ToString( CultureInfo.InvariantCulture );
        }
        while ( !_used.Add( id ) );
        return id;
    }
}

/// <summary>
/// The flow IDs of the IDs the documents of a flow repeat (#594). The documents join in one flow, where an ID names one
/// element: authors number the notes of each chapter alike, and without an ID of its own a note, its call or its backlink
/// would lead into the first chapter that uses the ID. Every carrier of an ID after the first in the flow gets a flow ID
/// of its own; a link to an ID of a document leads to the first element of that document that carries it, as it does in
/// the document, and the source anchors keep the author's IDs.
/// </summary>
internal sealed partial class PrintRepeatedIds
{
    private const string Prefix = "bookproof-print-repeated-";

    private readonly Dictionary<IElement, string> _elements = [];

    private readonly Dictionary<( string Path, string Id ), string> _targets = [];

    private readonly Dictionary<string, int> _carriers = new( StringComparer.Ordinal );

    private readonly HashSet<string> _replaced = new( StringComparer.Ordinal );

    /// <param name="documents">The book path and the document of each document in the order of the flow, with the flow ID of the element that stands for its root and body.</param>
    /// <param name="ids">The IDs of the flow, which give the new ones.</param>
    internal PrintRepeatedIds( IEnumerable<( string Path, IDocument Document, string FlowId )> documents, PrintIds ids )
    {
        var used = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var ( path, document, documentFlowId ) in documents )
        {
            var own = new Dictionary<string, int>( StringComparer.Ordinal );
            var body = document.Body;
            foreach ( var id in OfRootAndBody( document ) )
            {
                own.Add( id, 1 );
                _replaced.Add( id );
                _targets.Add( ( path, id ), documentFlowId );
            }

            foreach ( var element in body?.Descendants<IElement>() ?? [] )
            {
                if ( element.Id is not { Length: > 0 } id )
                    continue;

                var first = own.TryAdd( id, 0 );
                own[ id ] ++;
                if ( first && !used.Contains( id ) )
                    continue;

                var flowId = ids.Next( Prefix );
                _elements.Add( element, flowId );
                _replaced.Add( id );
                if ( first )
                {
                    _targets.Add( ( path, id ), flowId );
                }
            }

            foreach ( var ( id, count ) in own.Where( entry => entry.Value > 1 ) )
            {
                _carriers.Add( Target( path, id ), count );
            }

            used.UnionWith( own.Keys );
        }
    }

    /// <summary>The author's IDs that an element of the flow has in the book and not in the flow, which lists them on it for the book's stylesheets (#450).</summary>
    internal IEnumerable<string> Replaced => _replaced;

    /// <summary>The IDs a document states on its root and its body, for which one element of the flow stands.</summary>
    internal static IEnumerable<string> OfRootAndBody( IDocument document ) =>
        new[] { document.DocumentElement, document.Body }
            .Select( element => element?.Id )
            .Where( id => id is { Length: > 0 } )
            .Distinct( StringComparer.Ordinal )!;

    /// <summary>The flow ID an element gets in place of the ID it repeats, or null where it keeps its own.</summary>
    internal string? Of( IElement element ) => _elements.GetValueOrDefault( element );

    /// <summary>The flow ID of the element a link to an ID of a document leads to.</summary>
    internal string Target( string path, string id ) => _targets.GetValueOrDefault( ( path, id ), id );

    /// <summary>
    /// A CSS text of a document, or a presentation attribute of a drawing, with the flow ID of each element it takes a gradient, a pattern, a clip, a mask, a filter
    /// or a marker from. Programs give these the same few IDs in every drawing they write.
    /// </summary>
    internal string InStyle( string path, string css ) =>
        LocalAddress().Replace( css, address => Target( path, Uri.UnescapeDataString( address.Value ) ) );

    /// <summary>A list of IDs of a document, parted by spaces, with their flow IDs.</summary>
    internal string InList( string path, string list ) => string.Join( ' ', list.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Select( id => Target( path, id ) ) );

    /// <summary>The ID in a CSS address that names an element of its own document.</summary>
    [ GeneratedRegex( """(?<=url\(\s*["']?#)[^"'()\s]+(?=["']?\s*\))""", RegexOptions.IgnoreCase ) ]
    private static partial Regex LocalAddress();

    /// <summary>How many elements of its document carry the ID of the element with this flow ID: more than one where the document repeats it.</summary>
    internal int Carriers( string flowId ) => _carriers.GetValueOrDefault( flowId, 1 );
}
