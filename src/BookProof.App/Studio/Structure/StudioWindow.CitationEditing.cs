namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task AddCitationAsync() => RunCitationDialogAsync( ReferenceCommandBindings.Add,
        ( workflow, input, ct ) => workflow.InsertAsync( input, context => _runtime.ReferenceDialogs.CitationInsertAsync( this, context ), ct ) );

    private Task LinkExistingCitationAsync() => RunCitationDialogAsync( ReferenceCommandBindings.Link,
        ( workflow, input, ct ) => workflow.LinkAsync( input, ( link, records ) => _runtime.ReferenceDialogs.CitationLinkAsync( this, link, records ), ct ) );

    private Task EditCitationAsync() => RunCitationDialogAsync( ReferenceCommandBindings.Edit,
        ( workflow, input, ct ) => workflow.EditAsync( input, ( occurrence, records ) => _runtime.ReferenceDialogs.CitationEditAsync( this, occurrence, records ), ct ) );

    private Task RunCitationDialogAsync( string command, Func<CitationEditWorkflow, CitationSourceRange, CancellationToken, Task<CitationEditResult?>> edit )
        => ContentEdits.RunDialogAsync( command,
            async ( context, work ) =>
        {
            var selection = context.Selection;
            var range = command == ReferenceCommandBindings.Add ? SourceSelectionState.TextRange( selection ) : selection.Range;
            var input = new CitationSourceRange( selection.Source.Buffer, selection.Source.Text, range.Anchor, range.Active );
            var workflow = new CitationEditWorkflow( () => work.IsCurrent && ContentEdits.IsCurrent( context ) ? Session : null );
            var result = await edit( workflow, input, work.Token );
            if ( result?.Source is { } source )
            {
                await ContentEdits.ShowTransactionAsync( selection, source, result.Message );
                return;
            }
            ReportCitationEdit( result );
        } );

    private Task UnlinkCitationsAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( ReferenceCommandBindings.Unlink ) )
            return;
        var input = ContentEditingUnavailable() is null ? Selections.Peek() : null;
        var workflow = new CitationEditWorkflow( () => work.IsCurrent && !_closed && !FileWriteInProgress ? Session : null );
        ReportCitationEdit( await workflow.UnlinkAsync( input is null ? null : new( input.Source.Buffer, input.Source.Text, input.Range.Anchor, input.Range.Active ),
            ( scopes, initial ) => _runtime.ReferenceDialogs.UnlinkCitationsAsync( this, scopes, initial ),
            work.Token ) );
    } );

    private void ReportCitationEdit( CitationEditResult? result )
    {
        if ( result is null )
            return;
        if ( result.Changed )
        {
            UpdateContentCommands();
        }
        GlobalStatus.Text = result.Message;
    }
}
