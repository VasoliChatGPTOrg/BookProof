using Vipl.BookProof.App.Dialogs.Proofing;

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

    private string? ProofingOptionsUnavailable() => Session.Project.After is { IsEpub: true } ? null : UiText.OpenARevisionEPUBFirst;

    private async Task EditProofingSettingsAsync()
    {
        if ( CommandRefused( "proof-options" ) )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var current = State.Proofing;
        var answer = await new ProofingSettingsDialog( current ).ShowDialog<ProofingSettings?>( this ).ConfigureAwait(false);
        if ( answer is null || answer == current )
            return;
        if ( _closed || !ReferenceEquals( session, Session ) || version != session.ChangeVersion || State.Proofing != current )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        State.Proofing = answer;
        _proofingScopeOverride = null;
        session.Touch();
        UpdateContentCommands();
    }
}
