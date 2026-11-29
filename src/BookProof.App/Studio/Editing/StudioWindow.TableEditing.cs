namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Control TableEditingControls() => new StackPanel
    {
        Children =
        {
            Cmd( "table-row-below", UiText.AddTableRowBelow, "table" ), Cmd( "table-column-after", UiText.AddTableColumnAfter, "table" )
        }
    };

    private async Task EditTableCommandAsync( string id )
    {
        if ( id is "insert-table" or "table-caption" )
        {
            await EditTableDialogAsync( id );
            return;
        }
        if ( CommandRefused( id ) )
            return;
        var operation = TableEditingCommands.Actions.Single( action => action.Id == id ).Operation;
        var profile = Session.Project.Profile;
        var version = Session.ChangeVersion;
        await TransformContentAsync( CaptureContentSelection(),
            ( source, anchor, active, ct ) => SourceTables.Apply( source, anchor, active, new( operation ), profile, ct ),
            UiText.TableUpdatedDraft,
            () => version == Session.ChangeVersion );
    }

    private Task EditTableDialogAsync( string id ) => RunContentDialogAsync( id,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await DescribeContentAsync( input, work, SourceTables.Describe );
        if ( !Current() )
            return;
        if ( id == "table-caption" && !target.Existing )
        {
            throw new InvalidDataException( BookProof.Core.Localization.ErrorText.SelectTableCellFirst );
        }
        var initial = TableEditingCommands.Actions.Single( action => action.Id == id ).Operation;
        var choice = await Dialogs.TableAsync( this, target, initial );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceTables.Apply( source, anchor, active, choice, context.Profile, ct ),
            UiText.TableUpdatedDraft, Current );

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private Task EditCaptionAsync() => RunContentDialogAsync( "insert-caption",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await DescribeContentAsync( input, work, SourceCaptions.Describe );
        if ( target is null || !work.IsCurrent || !CurrentContentDialog( context ) )
            return;
        var text = await new CaptionDialog( target ).ShowDialog<string?>( this );
        if ( text is null || text == target.Text )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        var result = await Session.ApplyCaptionAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, text, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.CaptionApplied );
    } );

    private void RegisterTableCommands()
    {
        _commandRouter.Register( TableEditingCommands.Ids.ToArray(), EditTableCommandAsync, _ => ContentEditingUnavailable() );
        _commandRouter.Register( "insert-caption", EditCaptionAsync, () => ContentEditingUnavailable() ??
            ( RibbonElementIsInside( HtmlTags.Table ) || RibbonElementIsInside( HtmlTags.Figure ) ? null : UiText.SelectMatchingDocumentObject ) );
        _commandRouter.Register( "table-delete",
            () => RemoveContentAsync( "table-delete", "StudioDeleteTableDialog", UiText.RibbonDeleteTable,
                UiText.DeleteSelectedTableConfirmation, UiText.TableEditContextChanged, UiText.SelectedTableDeleted, Session.DeleteTableAsync ),
            () => ContentEditingUnavailable() ?? ( RibbonElementIsInside( HtmlTags.Table ) ? null : UiText.SelectMatchingDocumentObject ) );
    }
}
