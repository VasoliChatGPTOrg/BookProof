namespace Vipl.BookProof.Print;

/// <summary>
/// The source anchor of every element of the flow, by the <c>id</c> the engine reports for the block a line belongs to.
/// An element without an ID of its own carries a generated one; an ID the author used in several documents keeps every
/// document's anchor, and <see cref="Cursor"/> tells them apart by reading order.
/// </summary>
internal sealed class PrintAnchors
{
    private readonly Dictionary<string, List<( int Document, StructureAnchor Anchor )>> _byId = new( StringComparer.Ordinal );

    private readonly Dictionary<( string Path, string Fragment ), string> _ids = [];

    /// <summary>The flow ID of the element of a document that an ID of its own or an element path names, or null when the flow has no such element.</summary>
    internal string? Find( string path, string fragment ) => _ids.GetValueOrDefault( ( path, fragment ) );

    internal void Add( string id, int document, StructureAnchor anchor )
    {
        _ids.TryAdd( ( anchor.Path, anchor.ElementPath ), id );
        if ( anchor.ElementId is { } own )
        {
            _ids.TryAdd( ( anchor.Path, own ), id );
        }


        if ( !_byId.TryGetValue( id, out var anchors ) )
        {
            anchors = [];
            _byId.Add( id, anchors );
        }
        anchors.Add( ( document, anchor ) );
    }

    /// <summary>Resolves the lines of the layout one after another in reading order.</summary>
    internal Cursor Read() => new( this );

    /// <summary>
    /// The document of the line read last. The documents follow each other in the flow, so an ID several documents use
    /// belongs to the first of them that does not come before the document of the line read before it.
    /// </summary>
    internal sealed class Cursor( PrintAnchors anchors )
    {
        private int _document;

        internal StructureAnchor? Next( string? elementId )
        {
            if ( elementId is null || !anchors._byId.TryGetValue( elementId, out var candidates ) )
                return null;

            var ( document, anchor ) = candidates.FirstOrDefault( candidate => candidate.Document >= _document, candidates[ ^ 1 ] );
            _document = document;
            return anchor;
        }
    }
}
