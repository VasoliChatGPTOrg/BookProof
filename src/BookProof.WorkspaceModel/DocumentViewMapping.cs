namespace Vipl.BookProof.WorkspaceModel;

public static class DocumentViewMapping
{
    public static void MapView( this SourceFileTransformation change, DocumentViewState view )
    {
        view.SelectionStart = change.MapOffset( view.SelectionStart );
        view.SelectionEnd = change.MapOffset( view.SelectionEnd );
        view.Position = change.MapLocation( view.Position );
        if ( view.Selection is { } selection )
        {
            view.Selection = new( change.MapLocation( selection.Anchor )!, change.MapLocation( selection.Active )! );
        }
        view.Reading = change.MapReading( view.Reading );
        view.CodeReading = change.MapReading( view.CodeReading );
        view.DesignReading = change.MapReading( view.DesignReading );
    }
}
