namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterProofingScans()
    {
        ProofingScanCommands commands = new( () => ActiveProofing, () => _proofingScopes.Current( State ), InlineFormattingUnavailable,
            ContentEditingUnavailable, UiText.Lookup );
        commands.Register( _commandRouter,
            command => _sourceEdits.RunAsync( work => ReviewIssues.CheckAsync( command, work ) ),
            () => _sourceEdits.RunAsync( ReviewIssues.ReviewOcrAsync ),
            () => _sourceEdits.RunAsync( ReviewIssues.CleanUpLigaturesAsync ) );
    }
}
