namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ShowOcrProofingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( ProofingScanCommands.Ocr ) )
            return;
        var request = CaptureProofingScope();
        if ( await ReviewIssues.ReviewOcrAsync( request, Current, work.Token ) is not { } target )
            return;
        if ( Selections.UsesCode )
        {
            State.ViewFor( target.Side, target.Path ).Editor = EditorView.Code;
        }
        await OpenExplorerLocationAsync( target );
        return;

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );
}
