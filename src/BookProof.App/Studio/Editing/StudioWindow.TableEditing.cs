namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private StackPanel? _inspectorTableActions;

    /// <summary>The Inspector's table actions, shown only while the selection is inside a table.</summary>
    private Control TableEditingControls() => _inspectorTableActions = Named( "StudioInspectorTableActions", new StackPanel
    {
        IsVisible = false,
        Children =
        {
            Cmd( "table-row-below", RichContentText.AddTableRowBelow, "table" ), Cmd( "table-column-after", RichContentText.AddTableColumnAfter, "table" )
        }
    } );

    private void ShowInspectorTableActions() => _inspectorTableActions?.IsVisible = ContextUnavailable( StudioRibbonTab.Table ) is null;

    private Task EditTableCommandAsync( TableTransform transform ) => ContentEdits.TransformAsync( Selections.Capture(),
        transform.Apply, RichContentText.TableUpdatedDraft, transform.IsCurrent );

    private Task EditTableDialogAsync( TableCommand command ) => RunRichContentAsync( command.Id, edit => edit.EditTableDialogAsync( command ) );

    private Task EditCaptionAsync() => RunRichContentAsync( "insert-caption", edit => edit.EditCaptionAsync() );

    private Task GenerateFigureListAsync() => RunRichContentAsync( "list-of-figures", edit => edit.GenerateFigureListAsync( UiText.RibbonListOfFigures ) );

    private void RegisterTableCommands()
    {
        _commandRouter.Register( "list-of-figures", GenerateFigureListAsync, ContentEditingUnavailable );
        TableCommands commands = new( () => SessionParticipants?.Find<RichContentSession>(), ContentEditingUnavailable,
            () => RibbonElementIsInside( HtmlTags.Table ), UiText.Lookup );
        commands.Register( _commandRouter, EditTableDialogAsync, EditTableCommandAsync );
        _commandRouter.Register( "insert-caption", EditCaptionAsync, () => ContentEditingUnavailable() ??
            ( RibbonElementIsInside( HtmlTags.Table ) || RibbonElementIsInside( HtmlTags.Figure ) ? null : UiText.SelectMatchingDocumentObject ) );
        _commandRouter.Register( "table-delete",
            () => RemoveContentAsync( "table-delete", "StudioDeleteTableDialog", UiText.RibbonDeleteTable,
                UiText.DeleteSelectedTableConfirmation, RichContentText.TableEditContextChanged, UiText.SelectedTableDeleted, Session.DeleteTableAsync ),
            () => ContentEditingUnavailable() ?? ( RibbonElementIsInside( HtmlTags.Table ) ? null : UiText.SelectMatchingDocumentObject ) );
    }
}
