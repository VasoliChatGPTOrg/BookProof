namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterPendingDraftCommands() => _commandRouter.Register( "drafts", ShowPendingDraftsAsync, PendingDraftsUnavailable );

    private string? PendingDraftsUnavailable() => FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish
        : Session.Project.After is null ? UiText.OpenARevisionEPUBFirst : null;

    private async Task ShowPendingDraftsAsync()
    {
        if ( CommandRefused( "drafts" ) )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var choice = await Dialogs.PendingDraftsAsync( this, session.CaptureChanges(), State.ActivePath );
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
                await ApplySourceDraftsAsync();
            }
            return;
        }
        if ( choice.Path is not { } path || Session.FindBuffer( BookSide.Revision, path ) is not { Modified: true } buffer )
            return;
        if ( buffer.Diagnostic is { } diagnostic )
        {
            await NavigateSourceDiagnosticAsync( new( buffer, buffer.Draft, diagnostic, buffer.Modified ) );
        }
        else
        {
            ActivateBookSource( BookSide.Revision, path );
            await SetActiveEditorAsync( EditorView.Code );
        }
    }

    private async Task ApplySourceDraftsAsync()
    {
        await Session.ApplyDraftsAsync();
        await RefreshLiveAsync();
    }
}
