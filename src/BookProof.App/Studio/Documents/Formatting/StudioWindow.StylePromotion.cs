namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string UpdateStyleCommand = "update-style-from-selection";
    private const string UpdateStylePrefix = "update-style:";

    private Task UpdateNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( UpdateStyleCommand ) )
            return;
        var context = CaptureParagraphDialog();
        var preview = Session.PreviewStyleUpdate( context.Selection, id, context.Range, work.Token );
        var changes = await Dialogs.StyleUpdateAsync( this, preview );
        if ( changes is null || !work.IsCurrent )
            return;
        if ( !ParagraphDialogCurrent( context ) )
        {
            GlobalStatus.Text = UiText.DirectParagraphTargetChanged;
            return;
        }

        await Session.UpdateStyleFromSelectionAsync( preview, changes, work.Token );
        StyleSelection = context.Selection with
        {
            Revision = Session.Open( context.Selection.Side, context.Selection.Path ).Revision
        };
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.NamedStyleUpdatedFromSelection, preview.Name );
    } );
}
