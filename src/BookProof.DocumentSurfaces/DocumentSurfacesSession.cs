using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Coordinates the active book tab with the order kept in the project. The strip can display book sides in Compare.</summary>
public sealed class DocumentSurfacesSession : ISessionParticipant<EditingSession>
{
    internal EditingSession? Editing { get; private set; }

    internal bool IsOpen => Editing is not null;

    public DocumentLocation? Active
    {
        get
        {
            if ( Editing is not { Workspace: { Mode: WorkMode.Edit, ActivePath: { } path } state } session )
                return null;
            var side = state.ActiveSide;
            return session.BookFor( side ) is { } book && WorkspaceState.IsTextResource( book, path ) ? new( side, path ) : null;
        }
    }

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => Editing = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // Design can change the active document before the selected tab catches up. Resolve the location at dispatch.
    }

    public void Dispose() => Editing = null;

    public int? Adjacent( IReadOnlyList<DocumentLocation?> tabs, int selected, int direction )
    {
        if ( Editing is null || tabs.Count < 2 )
            return null;
        if ( Active is { } active )
        {
            for ( var i = 0; i < tabs.Count; i ++ )
            {
                if ( tabs[ i ] is { } tab && tab.Side == active.Side && tab.Path == active.Path )
                    return ( i + direction + tabs.Count ) % tabs.Count;
            }
        }
        if ( selected < 0 || selected >= tabs.Count )
            return direction < 0 ? tabs.Count - 1 : 0;
        return ( selected + direction + tabs.Count ) % tabs.Count;
    }

    public bool CanMove( DocumentLocation location, int direction ) =>
        Editing?.Workspace.Mode == WorkMode.Edit && MoveTarget( location, direction, true ) is not null;

    /// <summary>Keyboard, menu and drag share a single boundary. Pinned documents lead in the order they were pinned.</summary>
    public int? Reorder( DocumentLocation location, int position, bool relative, Action beforeMove )
    {
        if ( Editing is not { } session || session.BookFor( location.Side ) is not { } book )
            return null;
        // The other book's strip may never have been shown. Only a move, never an availability query, initializes it.
        session.Workspace.OpenDocumentPathsFor( location.Side, book );
        if ( MoveTarget( location, position, relative ) is not { } target )
            return null;
        beforeMove();
        if ( !ReferenceEquals( book, Editing?.BookFor( location.Side ) ) || MoveTarget( location, position, relative ) != target )
            return null;
        var paths = session.Workspace.OpenDocuments[ location.Side ].ToList();
        paths.RemoveAt( target.From );
        paths.Insert( target.To, location.Path );
        session.Workspace.OpenDocuments[ location.Side ] = paths;
        return target.To;
    }

    private ( int From, int To )? MoveTarget( DocumentLocation location, int position, bool relative )
    {
        var side = location.Side;
        if ( Editing is not { } session || session.BookFor( side ) is not { } book ||
            !book.Resources.ContainsKey( location.Path ) || !session.Workspace.OpenDocuments.TryGetValue( side, out var paths ) )
            return null;
        var from = paths.IndexOf( location.Path );
        var to = relative ? from + position : position;
        if ( from < 0 || to < 0 || to >= paths.Count || from == to ||
            session.Workspace.IsPinned( side, location.Path ) || session.Workspace.IsPinned( side, paths[ to ] ) )
            return null;
        return ( from, to );
    }
}
