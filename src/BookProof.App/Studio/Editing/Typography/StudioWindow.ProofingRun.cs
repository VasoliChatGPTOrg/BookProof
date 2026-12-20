namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterProofingScans()
    {
        ProofingScanCommands commands = new( () => ActiveProofing, () => CurrentProofingScopeKind, InlineFormattingUnavailable,
            ContentEditingUnavailable, UiText.Lookup );
        commands.Register( _commandRouter, RunProofingAsync, ShowOcrProofingAsync, PreviewProofingLigaturesAsync );
    }

    private Task RunProofingAsync( string command ) => _sourceEdits.RunAsync( work =>
    {
        if ( CommandRefused( command ) )
            return Task.CompletedTask;
        var request = CaptureProofingScope();
        var settings = ProofingScanCommands.Settings( command, State.Proofing );
        return ReviewIssues.RunAsync( request, settings, () => work.IsCurrent && CurrentProofingScope( request ), work.Token );
    } );
}
