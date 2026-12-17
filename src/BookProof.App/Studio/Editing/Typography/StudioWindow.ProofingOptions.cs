namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ( WorkspaceState Workspace, ProofingScopeKind Scope )? _proofingScopeOverride;

    private ProofingScopeKind CurrentProofingScopeKind => _proofingScopeOverride is { } chosen && ReferenceEquals( chosen.Workspace, State )
        ? chosen.Scope : State.Proofing.DefaultScope;

    private static ProofingScopeKind? ProofingScopeForCommand( string command ) => command switch
    {
        "proof-scope-book" => ProofingScopeKind.Book,
        "proof-scope-section" => ProofingScopeKind.Section,
        "proof-scope-selection" => ProofingScopeKind.Selection,
        _ => null
    };

    private void RegisterProofingSettings()
    {
        ContentRefreshing += UpdateProofingFilterContext;
        ContentControlsChanged += UpdateProofingCounter;
        ProofingSettingsCommands commands = new( () => ActiveProofing, () => FileWriteInProgress, InlineFormattingUnavailable, UiText.Lookup );
        var workflow = new ProofingSettingsWorkflow( new ProofingSettingsHost( this ) );
        commands.Register( _commandRouter, workflow.Editors, ClearLiveResults );
    }
}
