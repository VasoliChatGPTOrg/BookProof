namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ActiveDocument ActiveDocument => field ??= new( () => Session );

    internal void ActivateBookSource( BookSide side, string path )
    {
        var book = Session.BookFor( side );
        if ( book is null )
            return;
        if ( PdfFocused || State.ActiveSide != side )
        {
            CancelSynchronization();
        }

        // The reader takes the pane over from a synchronization that is still moving it.
        if ( Views[ side ].DesignScroll is { } designScroll )
        {
            _syncScroll.Stop( designScroll );
        }

        ClearResourceInspection();
        ActiveDocument.Activate( side, book, path, () => SetWorkMode( WorkMode.Compare ) );
        UpdateDocumentStatus();
        UpdateEditorContext();
        UpdateStyleInspector();
    }
}
