namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string? OcrProofingUnavailable() => ProofingScopeUnavailable() ??
        ( State.Proofing.OcrProvider == OcrProofingProvider.Disabled ? UiText.OcrProofingProviderUnavailable : null );

    private Task ShowOcrProofingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "proof-ocr" ) )
            return;
        var request = CaptureProofingScope();
        var findings = await Task.Run( () => request.Sources.SelectMany( source =>
            source.Included( OcrFindings.Read( source.Text, source.Anchor, source.Active, work.Token ), finding => finding.Range ).Select( finding => ( source.Path, Finding: finding ) ) ).ToArray(),
            work.Token );
        if ( !Current() )
            return;
        var dialog = new OcrFindingsDialog( request.Label, findings );
        if ( await dialog.ShowDialog<DocumentLocation?>( this ) is { } target && Current() )
        {
            await OpenExplorerLocationAsync( target );
        }

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );
}
