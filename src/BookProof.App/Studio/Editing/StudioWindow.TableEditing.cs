using Vipl.BookProof.Core.Localization;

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
        transform.Apply, UiText.TableUpdatedDraft, transform.IsCurrent );

    private Task EditTableDialogAsync( TableCommand command ) => ContentEdits.RunDialogAsync( command.Id,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await SourceContentEdits.DescribeAsync( input, work, SourceTables.Describe );
        if ( !Current() )
            return;
        if ( command.Operation == TableOperation.Caption && !target.Existing )
        {
            throw new InvalidDataException( RichContentText.SelectTableCellFirst );
        }
        var choice = await Dialogs.TableAsync( this, target, command.Operation );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        await ContentEdits.TransformAsync( input, ( source, anchor, active, ct ) => SourceTables.Apply( source, anchor, active, choice, context.Profile, ct ),
            UiText.TableUpdatedDraft, Current );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private Task EditCaptionAsync() => ContentEdits.RunDialogAsync( "insert-caption",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await SourceContentEdits.DescribeAsync( input, work, SourceCaptions.Describe );
        if ( target is null || !work.IsCurrent || !ContentEdits.IsCurrent( context ) )
            return;
        var text = await DialogViewWindow.ShowAsync<string?>( this, new CaptionDialog( target ) );
        if ( text is null || text == target.Text )
            return;
        if ( !work.IsCurrent || !ContentEdits.IsCurrent( context ) )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        var result = await Session.ApplyCaptionAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, text, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.CaptionApplied );
    } );

    /// <summary>
    /// Generates the list of figures from the book's captions after a preview. Figures without a unique identifier are
    /// listed without a link and counted in the result, so nothing is linked to a guessed target.
    /// </summary>
    private Task GenerateFigureListAsync() => ContentEdits.RunDialogAsync( "list-of-figures",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var figures = await Task.Run( () => FigureList.Discover( input.Source.Book, work.Token ), work.Token );
        if ( !Current() )
            return;
        if ( figures.Length == 0 )
        {
            await new DialogViewWindow( new RibbonNoticeDialog( UiText.RibbonListOfFigures, UiText.NoCaptionedFigures ) ).ShowDialog( this );
            return;
        }
        var unlinked = figures.Count( figure => figure.Id is null );
        string[] lines = [ .. figures.Select( ( figure, index ) => UiText.Format( UiText.FigureListPreviewLine, index + 1, figure.Label, figure.Path ) ) ];
        var message = unlinked == 0 ? UiText.Format( UiText.FigureListPreview, figures.Length ) : UiText.Format( UiText.FigureListPreviewUnlinked, figures.Length, unlinked );
        if ( !await DialogViewWindow.ShowAsync<bool>( this, new GeneratedListDialog( UiText.RibbonListOfFigures, message, lines ) ) )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        var result = await Session.ApplyFigureListAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, UiText.RibbonListOfFigures, figures, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.Format( UiText.FigureListGenerated, figures.Length ) );
        return;
        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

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
                UiText.DeleteSelectedTableConfirmation, UiText.TableEditContextChanged, UiText.SelectedTableDeleted, Session.DeleteTableAsync ),
            () => ContentEditingUnavailable() ?? ( RibbonElementIsInside( HtmlTags.Table ) ? null : UiText.SelectMatchingDocumentObject ) );
    }
}
