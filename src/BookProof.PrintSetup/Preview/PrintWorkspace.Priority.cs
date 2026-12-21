namespace Vipl.BookProof.PrintSetup;

public sealed partial class PrintWorkspace
{
    // An older profile can remain visible while the current range is still rendering.
    private bool HasCurrentRange => PrintPreview.PartialPreview && !_previewDocuments.IsEmpty;

    private bool TryStepBeyondRange( bool forward )
    {
        var panel = PrintPreview;
        if ( !HasCurrentRange || panel.View.Surface != PrintPreviewSurface.Pages || panel.View.Compare
            || panel.Plan is not { } plan || plan.CanStep( panel.View, forward ) || _refreshRange is not { } refresh
            || Session.Project.After is not { } book )
            return false;

        var boundary = forward ? _previewDocuments[ ^ 1 ] : _previewDocuments[ 0 ];
        var paths = book.Documents.Select( document => document.Path ).ToList();
        var index = paths.IndexOf( boundary );
        var adjacent = index + ( forward ? 1 : - 1 );
        if ( index < 0 || adjacent < 0 || adjacent >= paths.Count )
            return false;

        _requested = new( paths[ adjacent ], null )
        {
            LastPage = !forward
        };
        _ = refresh();
        return true;
    }

    private static PrintPosition? EditorPosition( EditingSession session )
    {
        if ( session.Project.After is not { } book || session.Workspace.PeekResourceFor( BookSide.Revision, book ) is not { } path )
            return null;
        var view = session.Workspace.ViewFor( BookSide.Revision, path );
        var location = view.Reading?.Location ?? view.Position;
        if ( location?.ElementId is { Length: > 0 } id )
            return new( path, id );
        if ( location?.BlockIndex is not { } index || book.FindDocument( path ) is not { } document )
            return new( path, null );

        var element = DocumentBlocks.GetBlocks( document.Dom ).ElementAtOrDefault( index );
        if ( element is null || element.Id is { Length: > 0 } )
            return new( path, element?.Id );

        // Same-name sibling ordinals match the source paths retained by the print engine.
        Stack<string> parts = new();
        while ( element.ParentElement is { } parent )
        {
            var ordinal = 1;
            for ( var sibling = element.PreviousElementSibling; sibling is not null; sibling = sibling.PreviousElementSibling )
            {
                if ( sibling.LocalName == element.LocalName )
                {
                    ordinal ++;
                }
            }
            parts.Push( FormattableString.Invariant( $"{element.LocalName}[{ordinal}]" ) );
            element = parent;
        }

        return new( path, $"/{element.LocalName}/{string.Join( '/', parts )}" );
    }

    // #702. Preserve whole XHTML documents. Image and font sizes do not measure pagination work.
    private static bool IsLongBook( BookSnapshot snapshot )
    {
        const int largeBookBytes = 128 * 1024;
        return snapshot.ReadingOrder.Length > 1 && snapshot.ReadingOrder.Sum( path =>
            snapshot.TryGetResource( path, out var content ) ? ( long ) content.Length : 0 ) >= largeBookBytes;
    }

    private static BookSnapshot? PreviewRange( BookSnapshot snapshot, PrintPosition? position )
    {
        const int nearbyBytes = 16 * 1024;
        var paths = snapshot.ReadingOrder;
        var start = position is null ? 0 : Math.Max( 0, paths.IndexOf( position.Path ) );
        var end = start + 1;
        if ( !snapshot.TryGetResource( paths[ start ], out var current ) )
            return null;
        long bytes = current.Length;
        while ( position?.LastPage != true && end < paths.Length && snapshot.TryGetResource( paths[ end ], out var next ) && ( bytes += next.Length ) <= nearbyBytes )
        {
            end ++;
        }
        return snapshot.ReadingRange( start, end - start );
    }

    private async Task<PrintArtifacts?> TryPreviewAsync( BookSnapshot range, PrintProfile profile, CancellationToken cancellationToken )
    {
        try
        {
            return await host.RenderAsync( range, profile, cancellationToken );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            // A partial spine can lack targets required by the profile. Only the full render is authoritative.
            return null;
        }
    }
}
