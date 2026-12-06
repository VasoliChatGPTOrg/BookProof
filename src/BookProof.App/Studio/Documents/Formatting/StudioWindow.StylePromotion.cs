namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string UpdateStyleCommand = "update-style-from-selection";
    private const string UpdateStylePrefix = "update-style:";
    private const string StyleFromSelectionCommand = "style-from-selection";

    private Task UpdateNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( UpdateStyleCommand ) )
            return;
        var context = CaptureParagraphDialog();
        var preview = Session.PreviewStyleUpdate( context.Selection, id, context.Range, work.Token );
        var changes = await Dialogs.StyleUpdateAsync( this, preview ).ConfigureAwait(false);
        if ( changes is null || !work.IsCurrent )
            return;
        if ( !ParagraphDialogCurrent( context ) )
        {
            GlobalStatus.Text = UiText.DirectParagraphTargetChanged;
            return;
        }

        await Session.UpdateStyleFromSelectionAsync( preview, changes, work.Token ).ConfigureAwait(false);
        StyleSelection = context.Selection with
        {
            Revision = Session.Open( context.Selection.Side, context.Selection.Path ).Revision
        };
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.NamedStyleUpdatedFromSelection, preview.Name );
    } );

    /// <summary>
    /// Creates a new style from the checked local properties of the selected paragraphs. The paragraphs and the existing styles
    /// stay as they are; cancelling leaves the book untouched.
    /// </summary>
    private Task CreateStyleFromSelectionAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( StyleFromSelectionCommand ) )
            return;
        var context = CaptureParagraphDialog();
        var seed = Session.PreviewStyleFromSelection( context.Selection, UiText.NewStyle, context.Range, work.Token );
        var choice = await Dialogs.StyleFromSelectionAsync( this, seed, UiText.Format( UiText.StyleFromSelectionName, BookStyles.DisplayName( seed.Template ) ) ).ConfigureAwait(false);
        if ( choice is null || !work.IsCurrent )
            return;
        if ( !ParagraphDialogCurrent( context ) )
        {
            GlobalStatus.Text = UiText.DirectParagraphTargetChanged;
            return;
        }

        var created = await Session.CreateStyleFromSelectionAsync( seed, choice.Name, choice.Properties, work.Token ).ConfigureAwait(false);
        _selectedStyleId = created.Id;
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.StyleCreatedFromSelection, BookStyles.DisplayName( created ), created.Selector );
    } );
}
