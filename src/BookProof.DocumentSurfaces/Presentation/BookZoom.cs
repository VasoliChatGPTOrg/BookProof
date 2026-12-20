namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Book zoom is either shared by the comparison or applied to every text resource of one book.</summary>
public static class BookZoom
{
    public static ModuleCapability Capability { get; } = new( "book-zoom" );

    public static void Apply( EditingSession session, BookSide side, double zoom, bool uniform )
    {
        if ( session.BookFor( side ) is not { } book )
            return;
        var normalized = DocumentViewState.NormalizeZoom( zoom );
        var state = session.Workspace;
        if ( uniform )
        {
            state.UniformComparison = state.UniformComparison with
            {
                Zoom = normalized
            };
            return;
        }
        foreach ( var resource in book.GetResourceCatalog().Where( resource => resource.IsText ) )
        {
            state.ViewFor( side, resource.Path ).Zoom = normalized;
        }
    }
}
