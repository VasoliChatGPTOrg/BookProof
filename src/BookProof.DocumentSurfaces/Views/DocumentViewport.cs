namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Stores one logical reading position and independent scroll anchors for the rendered and source views.</summary>
public static class DocumentViewport
{
    // Reflow can report the same anchor again with a rounding difference in the fraction of the top line.
    private const double UnmovedFraction = 1e-6;

    /// <summary>Returns whether the active renderer moved enough to navigate a linked pane.</summary>
    public static bool Store( WorkspaceState state, ReadingPosition reading, EditorView renderer, bool active )
    {
        var side = reading.Location.Side;
        var path = reading.Location.Path;
        var code = renderer == EditorView.Code;
        var resources = code ? state.CodeReadingResources : state.DesignReadingResources;
        var view = state.ViewFor( side, path );
        var previous = code ? view.CodeReading : view.DesignReading;
        var sameResource = resources.GetValueOrDefault( side ) == path;
        resources[ side ] = path;
        if ( code )
        {
            view.CodeReading = reading;
        }
        else
        {
            view.DesignReading = reading;
        }
        if ( !active )
            return false;
        view.Reading = reading;
        state.ReadingResources[ side ] = path;
        return !sameResource || previous is null || previous.Location != reading.Location || Math.Abs( previous.Fraction - reading.Fraction ) >= UnmovedFraction;
    }

    /// <summary>Remember another chapter only in continuous reading, and only while that chapter still belongs to the book.</summary>
    public static ReadingPosition? Restore( WorkspaceState state, BookSide side, Book book, string active, EditorView renderer, bool independent = false )
    {
        var view = state.ViewFor( side, Resource( state.ReadingResources ) );
        var reading = view.Reading ?? ( view.Position is null ? null : new ReadingPosition( view.Position ) );
        if ( !independent )
            return reading;
        var code = renderer == EditorView.Code;
        var preference = state.ViewFor( side, Resource( code ? state.CodeReadingResources : state.DesignReadingResources ) );
        return ( code ? preference.CodeReading : preference.DesignReading ) ?? reading;

        string Resource( IReadOnlyDictionary<BookSide, string> resources ) =>
            state.ScopeFor( side, book ) == BookViewScope.EntireEpub && resources.TryGetValue( side, out var remembered ) &&
            book.FindDocument( remembered ) is not null ? remembered : active;
    }
}
