namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingSettingsWorkflow( IProofingSettingsHost host )
{
    private WorkspaceState State => host.Session.Workspace;

    public ProofingEditors Editors => new(
        Options: EditProofingSettingsAsync,
        Rules: EditProofingRulesAsync,
        Replacements: EditAutocorrectListAsync,
        Autocorrect: EditAutocorrectOptionsAsync,
        Languages: EditProofingLanguagesAsync,
        Dictionaries: ManageProofingDictionariesAsync,
        Import: ImportProofingDictionaryAsync,
        Export: ExportProofingDictionaryAsync,
        AddTerm: AddProofingTermAsync,
        Ignores: ManageProofingIgnoresAsync );

    private Task RunProofingProjectDialogAsync( string command, Func<EditingSession, Book, Func<bool>, CancellationToken, Task> show ) =>
        host.RunAsync( work =>
        {
            if ( host.Refused( command ) || host.CaptureProject() is not { } project )
                return Task.CompletedTask;
            return show( project.Session, project.Book, () => work.IsCurrent && !host.Closed && project.IsCurrent(), work.Token );
        } );

    private void ChangeProofingSettings( Action change ) => host.Results.ChangeSettings( host.Session, change );
}
