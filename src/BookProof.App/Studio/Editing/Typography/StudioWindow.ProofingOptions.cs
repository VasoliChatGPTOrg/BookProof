using Vipl.BookProof.App.Dialogs.Proofing;
using Vipl.BookProof.Proofing;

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
        ProofingSettingsCommands commands = new( () => ActiveProofing, () => FileWriteInProgress, InlineFormattingUnavailable, UiText.Lookup );
        commands.Register( _commandRouter,
            new(
                Options: EditProofingSettingsAsync,
                Rules: EditProofingRulesAsync,
                Replacements: EditAutocorrectListAsync,
                Autocorrect: EditAutocorrectOptionsAsync,
                Languages: EditProofingLanguagesAsync,
                Dictionaries: ManageProofingDictionariesAsync,
                Import: ImportProofingDictionaryAsync,
                Export: ExportProofingDictionaryAsync,
                AddTerm: AddProofingTermAsync,
                Ignores: ManageProofingIgnoresAsync ),
            ClearLiveResults );
    }

    private string? ProofingOptionsUnavailable() => ProofingSession.Unavailable( ActiveProofing, UiText.Lookup );

    private async Task EditProofingSettingsAsync()
    {
        if ( ActiveProofing?.CaptureProject() is not { } project )
            return;
        var current = State.Proofing;
        var answer = await new ProofingSettingsDialog( current ).ShowDialog<ProofingSettings?>( this );
        if ( answer is null || answer == current )
            return;
        if ( _closed || !project.IsCurrent() || State.Proofing != current )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        State.Proofing = answer;
        _proofingScopeOverride = null;
        project.Session.Touch();
        UpdateContentCommands();
    }
}
