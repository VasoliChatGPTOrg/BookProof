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
            Cmd( "table-row-below", UiText.AddTableRowBelow, "table" ), Cmd( "table-column-after", UiText.AddTableColumnAfter, "table" )
        }
    } );

    private void ShowInspectorTableActions() => _inspectorTableActions?.IsVisible = ContextUnavailable( StudioRibbonTab.Table ) is null;

    private async Task EditTableCommandAsync( string id )
    {
        if ( id is "insert-table" or "table-caption" )
        {
            await EditTableDialogAsync( id ).ConfigureAwait(false);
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
            () => version == Session.ChangeVersion ).ConfigureAwait(false);
    }

    private Task EditTableDialogAsync( string id ) => RunContentDialogAsync( id,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await DescribeContentAsync( input, work, SourceTables.Describe ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( id == "table-caption" && !target.Existing )
        {
            throw new InvalidDataException( Vipl.BookProof.Core.Localization.ErrorText.SelectTableCellFirst );
        }
        var initial = TableEditingCommands.Actions.Single( action => action.Id == id ).Operation;
        var choice = await Dialogs.TableAsync( this, target, initial ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceTables.Apply( source, anchor, active, choice, context.Profile, ct ),
            UiText.TableUpdatedDraft, Current ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private Task EditCaptionAsync() => RunContentDialogAsync( "insert-caption",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var target = await DescribeContentAsync( input, work, SourceCaptions.Describe ).ConfigureAwait(false);
        if ( target is null || !work.IsCurrent || !CurrentContentDialog( context ) )
            return;
        var text = await new CaptionDialog( target ).ShowDialog<string?>( this ).ConfigureAwait(false);
        if ( text is null || text == target.Text )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        var result = await Session.ApplyCaptionAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, text, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, result, UiText.CaptionApplied ).ConfigureAwait(false);
    } );

    /// <summary>
    /// Generates the list of figures from the book's captions after a preview. Figures without a unique identifier are
    /// listed without a link and counted in the result, so nothing is linked to a guessed target.
    /// </summary>
    private Task GenerateFigureListAsync() => RunContentDialogAsync( "list-of-figures",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var figures = await Task.Run( () => FigureList.Discover( input.Source.Book, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( figures.Length == 0 )
        {
            await new RibbonNoticeDialog( UiText.RibbonListOfFigures, UiText.NoCaptionedFigures ).ShowDialog( this ).ConfigureAwait(false);
            return;
        }
        var unlinked = figures.Count( figure => figure.Id is null );
        string[] lines = [ .. figures.Select( ( figure, index ) => UiText.Format( UiText.FigureListPreviewLine, index + 1, figure.Label, figure.Path ) ) ];
        var message = unlinked == 0 ? UiText.Format( UiText.FigureListPreview, figures.Length ) : UiText.Format( UiText.FigureListPreviewUnlinked, figures.Length, unlinked );
        if ( !await new Vipl.BookProof.App.Dialogs.Publication.GeneratedListDialog( UiText.RibbonListOfFigures, message, lines ).ShowDialog<bool>( this ).ConfigureAwait(false) )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TableEditContextChanged;
            return;
        }
        var result = await Session.ApplyFigureListAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, UiText.RibbonListOfFigures, figures, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, result, UiText.Format( UiText.FigureListGenerated, figures.Length ) ).ConfigureAwait(false);
        return;
        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private void RegisterTableCommands()
    {
        _commandRouter.Register( "list-of-figures", GenerateFigureListAsync, ContentEditingUnavailable );
        _commandRouter.Register( TableEditingCommands.Ids.ToArray(), EditTableCommandAsync, _ => ContentEditingUnavailable() );
        _commandRouter.Register( "insert-caption", EditCaptionAsync, () => ContentEditingUnavailable() ??
            ( RibbonElementIsInside( HtmlTags.Table ) || RibbonElementIsInside( HtmlTags.Figure ) ? null : UiText.SelectMatchingDocumentObject ) );
        _commandRouter.Register( "table-delete",
            () => RemoveContentAsync( "table-delete", "StudioDeleteTableDialog", UiText.RibbonDeleteTable,
                UiText.DeleteSelectedTableConfirmation, UiText.TableEditContextChanged, UiText.SelectedTableDeleted, Session.DeleteTableAsync ),
            () => ContentEditingUnavailable() ?? ( RibbonElementIsInside( HtmlTags.Table ) ? null : UiText.SelectMatchingDocumentObject ) );
    }
}
