using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task UpdateNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( StyleCommands.Update ) )
            return;
        var context = CaptureParagraphDialog();
        var preview = Session.PreviewStyleUpdate( context.Selection, id, context.Range, work.Token );
        var changes = await Dialogs.StyleUpdateAsync( this, preview );
        if ( changes is null || !work.IsCurrent )
            return;
        if ( !ParagraphDialogCurrent( context ) )
        {
            GlobalStatus.Text = FormattingText.DirectParagraphTargetChanged;
            return;
        }

        await Session.UpdateStyleFromSelectionAsync( preview, changes, work.Token );
        StyleSelection = context.Selection with
        {
            Revision = Session.Open( context.Selection.Side, context.Selection.Path ).Revision
        };
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( FormattingText.NamedStyleUpdatedFromSelection, preview.Name );
    } );

    /// <summary>
    /// Creates a new style from the checked local properties of the selected paragraphs. The paragraphs and the existing styles
    /// stay as they are; cancelling leaves the book untouched.
    /// </summary>
    private Task CreateStyleFromSelectionAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( StyleCommands.FromSelection ) )
            return;
        var context = CaptureParagraphDialog();
        var seed = Session.PreviewStyleFromSelection( context.Selection, FormattingText.NewStyle, context.Range, work.Token );
        var choice = await Dialogs.StyleFromSelectionAsync( this, seed, UiText.Format( FormattingText.StyleFromSelectionName, BookStyles.DisplayName( seed.Template ) ) );
        if ( choice is null || !work.IsCurrent )
            return;
        if ( !ParagraphDialogCurrent( context ) )
        {
            GlobalStatus.Text = FormattingText.DirectParagraphTargetChanged;
            return;
        }

        var created = await Session.CreateStyleFromSelectionAsync( seed, choice.Name, choice.Properties, work.Token );
        _selectedStyleId = created.Id;
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( FormattingText.StyleCreatedFromSelection, BookStyles.DisplayName( created ), created.Selector );
    } );
}
