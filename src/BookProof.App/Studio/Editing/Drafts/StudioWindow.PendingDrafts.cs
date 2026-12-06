namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterPendingDraftCommands()
    {
        _commandRouter.Register( "drafts", ShowPendingDraftsAsync, PendingDraftsUnavailable );
        _commandRouter.Register( "apply-selected-drafts", ApplySelectedSourceDraftsAsync, SelectedDraftsUnavailable );
    }

    private string? PendingDraftsUnavailable() => FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish
        : Session.Project.After is null ? UiText.OpenARevisionEPUBFirst : null;

    private string? SelectedDraftsUnavailable() => PendingDraftsUnavailable() ?? ContentEditingUnavailable() ??
        ( Session.HasDrafts ? null : UiText.NoPendingDrafts );

    private Task ApplySelectedSourceDraftsAsync() => RunContentDialogAsync( "apply-selected-drafts",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var dialog = new PendingDraftsDialog( Session.CaptureChanges(), input.Source.Buffer.Path, selectSubset: true );
        if ( await dialog.ShowDialog<PendingDraftChoice?>( this ).ConfigureAwait(false) is not { SelectedPaths: { Count: > 0 } selected } )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) || SelectedDraftsUnavailable() is not null )
        {
            GlobalStatus.Text = UiText.PendingDraftListChanged;
            return;
        }
        await Session.ApplySelectedDraftsAsync( selected, work.Token ).ConfigureAwait(false);
        await RefreshLiveAsync( false ).ConfigureAwait(false);
    } );

    private async Task ShowPendingDraftsAsync()
    {
        if ( CommandRefused( "drafts" ) )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var choice = await Dialogs.PendingDraftsAsync( this, session.CaptureChanges(), State.ActivePath ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( _closed || !ReferenceEquals( Session, session ) || version != session.ChangeVersion )
        {
            GlobalStatus.Text = UiText.PendingDraftListChanged;
            return;
        }
        if ( choice.Action == PendingDraftAction.ApplyAll )
        {
            if ( !CommandRefused( FileCommandRules.Apply ) )
            {
                await ApplySourceDraftsAsync().ConfigureAwait(false);
            }
            return;
        }
        if ( choice.Path is not { } path || Session.FindBuffer( BookSide.Revision, path ) is not { Modified: true } buffer )
            return;
        if ( buffer.Diagnostic is { } diagnostic )
        {
            await NavigateSourceDiagnosticAsync( new( buffer, buffer.Draft, diagnostic, buffer.Modified ) ).ConfigureAwait(false);
        }
        else
        {
            ActivateBookSource( BookSide.Revision, path );
            await SetActiveEditorAsync( EditorView.Code ).ConfigureAwait(false);
        }
    }

    private async Task ApplySourceDraftsAsync()
    {
        await Session.ApplyDraftsAsync().ConfigureAwait(false);
        await RefreshLiveAsync().ConfigureAwait(false);
    }
}
