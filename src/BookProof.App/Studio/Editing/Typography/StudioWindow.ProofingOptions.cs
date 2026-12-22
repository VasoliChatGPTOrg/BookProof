namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProofingScopeCommands _proofingScopes = new();

    private ProofingSettingsWorkflow ProofingEditors => field ??= new( new ProofingSettingsHost( this ) );

    private void RegisterProofingSettings()
    {
        SessionViews.Add( StopLiveProofing, QueueLiveProofing );
        Activity.WaitWhenSettled( () => LiveProofingTask );
        ContentRefreshing += UpdateProofingFilterContext;
        ContentControlsChanged += UpdateProofingCounter;
        ProofingSettingsCommands commands = new( () => ActiveProofing, () => FileWriteInProgress, InlineFormattingUnavailable, UiText.Lookup );
        commands.Register( _commandRouter, ProofingEditors.Editors, ClearLiveResults );
    }
}
