namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProofingScopeCommands _proofingScopes = new();

    private ProofingScopeKind CurrentProofingScopeKind => _proofingScopes.Current( State );

    private void RegisterProofingSettings()
    {
        SessionViews.Add( StopLiveProofing, QueueLiveProofing );
        WaitWhenSettled( () => LiveProofingTask );
        ContentRefreshing += UpdateProofingFilterContext;
        ContentControlsChanged += UpdateProofingCounter;
        ProofingSettingsCommands commands = new( () => ActiveProofing, () => FileWriteInProgress, InlineFormattingUnavailable, UiText.Lookup );
        var workflow = new ProofingSettingsWorkflow( new ProofingSettingsHost( this ) );
        commands.Register( _commandRouter, workflow.Editors, ClearLiveResults );
    }
}
