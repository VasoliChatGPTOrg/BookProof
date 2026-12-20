namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditPageMarkerAsync() => RunRichContentAsync( MarkerCommands.Page, edit => edit.EditPageMarkerAsync() );

    private Task InsertNextPageMarkerAsync() => RunRichContentAsync( MarkerCommands.NextPage, edit => edit.InsertNextPageMarkerAsync() );

    /// <summary>
    /// Proposes the printed label that the calibration assigns to the current physical PDF page and inserts it only after
    /// the user approves it in the marker editor. A page with no label or with several refuses instead of inventing one.
    /// </summary>
    private async Task InsertPdfPageMarkerAsync()
    {
        var physical = Session.Project.PdfPage;
        var map = await GetNavigationMapAsync( CancellationToken.None );
        var page = map.PrintedPagesOn( physical, Session.Project.PageMapping ) switch
        {
            [ var only ] => only,
            [] => throw new BookOperationRefusedException( UiText.Format( UiText.PdfPageHasNoPrintedLabel, physical ) ),
            _ => throw new BookOperationRefusedException( UiText.Format( UiText.PdfPageLabelAmbiguous, physical ) )
        };
        await RunRichContentAsync( MarkerCommands.ScanPage, edit => edit.EditPageMarkerAsync( page.Label ) );
    }

    private void RegisterPageMarkerCommands()
    {
        MarkerCommands markers = new( ContentEditingUnavailable, () => !Session.Project.PdfContent.IsDefault, UiText.Lookup );
        markers.Register( _commandRouter, new( EditPageMarkerAsync, InsertNextPageMarkerAsync, InsertPdfPageMarkerAsync, InsertThematicBreakAsync, InsertAnchorAsync ) );
    }

    private Task InsertAnchorAsync() => RunRichContentAsync( MarkerCommands.Anchor, edit => edit.InsertAnchorAsync() );

    /// <summary>Inserts a thematic break at the caret as one undoable draft edit, splitting a paragraph when the caret is inside it.</summary>
    private async Task InsertThematicBreakAsync()
    {
        if ( CommandRefused( MarkerCommands.ThematicBreak ) )
            return;
        await ContentEdits.TransformAsync( SourceBreaks.InsertThematicBreak, UiText.ThematicBreakInserted );
    }
}
