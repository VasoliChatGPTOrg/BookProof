using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly WorkspaceRecovery? _recovery;

    internal string? RecoveryDirectory => _recovery?.Directory;

    private WorkspaceRecovery StartRecovery() => new( _runtime.Recovery.Root, () => Session, () => _liveProjectPath, () => Options.Timing.RecoveryMilliseconds, RecoveryWriteFailed );

    private void RecoveryWriteFailed( Exception error )
    {
        var failure = OperationFailure( error, ShellText.Project, UiText.RecoveryCopyCouldNotBeWritten );
        if ( !_closed && failure is not null )
        {
            GlobalStatus.Text = failure;
        }
    }

    internal Task WriteRecoveryVersionAsync() => _recovery?.WriteAsync() ?? Task.CompletedTask;

    internal async Task OfferRecoveryAsync()
    {
        if ( _recovery is null || _closed )
            return;
        try
        {
            await _recovery.OfferAsync( versions => Dialogs.RecoveryAsync( this, versions ), OpenRecoveryAsync, message => GlobalStatus.Text = message );
        }
        catch ( Exception error )
        {
            ShowOperationFailure( error, ShellText.Project, UiText.RecoveryCouldNotBeRestored );
        }
    }

    private async Task<bool> OpenRecoveryAsync( RecoveryRestore recovery )
    {
        var restored = false;
        var path = RecoverySession.ProjectArchive( recovery.Version );
        if ( recovery.Version.ProjectPath is { } project )
        {
            // On a phone the path stands for a document, whose access the system has to give again before the project can be saved (#575).
            await Storage.RefreshAsync( StorageProvider, project );
        }

        await ReplaceInputAsync( async request => restored = await ProjectReader.LoadProjectAsync( path, false, request, recovery ) );
        if ( restored )
        {
            // The drafts arrive after the views were built from the committed books, and Design shows a draft only when it is built.
            await RefreshAfterDraftEditAsync();
        }

        return restored;
    }
}
