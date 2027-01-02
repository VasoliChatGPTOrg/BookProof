namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Stores one logical reading position and independent scroll anchors for the rendered and source views.</summary>
public static class DocumentViewport
{
    /// <summary>Reflow and the offset of a line report the same anchor with a rounding difference in the fraction of the top line.</summary>
    public const double UnmovedFraction = 1e-6;

    /// <summary>When leaving continuous reading, keep each synchronized pane on its visible chapter.</summary>
    public static void ChangeScope( EditingSession session, BookViewScope scope, IReadOnlyDictionary<BookSide, bool> reading )
    {
        var state = session.Workspace;
        if ( scope == BookViewScope.CurrentHtml )
        {
            foreach ( var ( side, path ) in state.ReadingResources )
            {
                if ( reading.GetValueOrDefault( side ) && session.BookFor( side ) is { } book && WorkspaceState.IsTextResource( book, path ) )
                {
                    RememberDocument( state, side, path );
                }
            }
        }

        state.Scope = scope;
    }

    /// <summary>
    /// Remembers the document a side shows, as reading or synchronization moves it, and makes it the active path when that
    /// side is active. Returns whether the side is the active one.
    /// </summary>
    public static bool RememberDocument( WorkspaceState state, BookSide side, string path )
    {
        state.ActiveResources[ side ] = path;
        if ( state.ActiveSide != side )
            return false;

        state.ActivePath = path;
        return true;
    }

    /// <summary>
    /// Brings a document that the reader has chosen to the screen, at the place where it was read last or at its beginning (#709). The whole book shows the chapter that was read last, which
    /// may be another one; a single chapter is the active one already.
    /// </summary>
    public static void Choose( WorkspaceState state, BookSide side, Book book, string path )
    {
        if ( state.ScopeFor( side, book ) != BookViewScope.EntireEpub )
            return;
        var view = state.ViewFor( side, path );
        view.Reading ??= new( view.Position ?? new DocumentLocation( side, path )
        {
            BlockIndex = 0
        } );
        foreach ( var resources in new[] { state.ReadingResources, state.CodeReadingResources, state.DesignReadingResources } )
        {
            resources[ side ] = path;
        }
    }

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
        return !sameResource || previous is null || Moved( previous, reading );
    }

    /// <summary>Whether a viewport that stood at one place stands at another one, apart from rounding.</summary>
    public static bool Moved( ReadingPosition from, ReadingPosition to )
    {
        return from.Location != to.Location || Apart( from.Fraction, to.Fraction ) || Apart( from.SpaceLeft, to.SpaceLeft );

        static bool Apart( double left, double right ) => Math.Abs( left - right ) >= UnmovedFraction;
    }

    /// <summary>Remember another chapter only in continuous reading, and only while that chapter still belongs to the book.</summary>
    public static ReadingPosition? Restore( WorkspaceState state, BookSide side, Book book, string active, EditorView renderer, bool independent = false )
    {
        var reading = LastPlace( state.ViewFor( side, Resource( state.ReadingResources ) ) );
        return !independent ? reading :
            OwnPlace( state.ViewFor( side, Resource( renderer == EditorView.Code ? state.CodeReadingResources : state.DesignReadingResources ) ), renderer ) ?? reading;

        string Resource( IReadOnlyDictionary<BookSide, string> resources ) =>
            state.ScopeFor( side, book ) == BookViewScope.EntireEpub && resources.TryGetValue( side, out var remembered ) &&
            book.FindDocument( remembered ) is not null ? remembered : active;
    }

    /// <summary>The place that a view of one document shows: its own where Code and Design scroll apart, otherwise the one that was read last.</summary>
    public static ReadingPosition? PlaceIn( DocumentViewState view, EditorView renderer, bool independent = false ) =>
        ( independent ? OwnPlace( view, renderer ) : null ) ?? LastPlace( view );

    private static ReadingPosition? OwnPlace( DocumentViewState view, EditorView renderer ) => renderer == EditorView.Code ? view.CodeReading : view.DesignReading;

    private static ReadingPosition? LastPlace( DocumentViewState view ) => view.Reading ?? ( view.Position is null ? null : new ReadingPosition( view.Position ) );
}
