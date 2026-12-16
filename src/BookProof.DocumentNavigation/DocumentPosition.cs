namespace Vipl.BookProof.DocumentNavigation;

/// <summary>The resource, semantic position and fractional scroll shared by the status bar and synchronization.</summary>
public readonly record struct DocumentPosition( string? Path, DocumentLocation? Location, double Fraction )
{
    /// <summary>Continuous reading may have crossed into another chapter without moving the insertion point.</summary>
    public static DocumentPosition Resolve( WorkspaceState state, BookSide side, string? path, bool reading )
    {
        if ( reading && state.ReadingResources.TryGetValue( side, out var readingPath ) )
        {
            path = readingPath;
        }
        if ( path is null )
            return default;
        var view = state.ViewFor( side, path );
        var viewport = view.Reading;
        return reading ? new( path, viewport?.Location, viewport?.Fraction ?? 0 ) : new( path, view.Position ?? viewport?.Location, 0 );
    }
}
