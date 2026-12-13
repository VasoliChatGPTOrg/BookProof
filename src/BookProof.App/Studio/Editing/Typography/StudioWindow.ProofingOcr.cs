using Vipl.BookProof.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ShowOcrProofingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( ProofingScanCommands.Ocr ) )
            return;
        var request = CaptureProofingScope();
        var disabled = State.DisabledProofingRules.ToArray();
        var excluded = State.DisabledProofingLanguages.ToArray();
        var scan = request.Scan;
        var findings = await Task.Run( () => scan.InspectOcr( disabled, excluded, work.Token ), work.Token );
        if ( !Current() )
            return;
        var dialog = new OcrFindingsDialog( request.Label, findings );
        if ( await dialog.ShowDialog<DocumentLocation?>( this ) is not { } target || !Current() )
            return;
        if ( ContentUsesCode )
        {
            State.ViewFor( target.Side, target.Path ).Editor = EditorView.Code;
        }
        await OpenExplorerLocationAsync( target );
        return;

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );
}
