namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? OcrProofingUnavailable() => ProofingScopeUnavailable() ??
        ( State.Proofing.OcrProvider == OcrProofingProvider.Disabled ? UiText.OcrProofingProviderUnavailable : null );

    private Task ShowOcrProofingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "proof-ocr" ) )
            return;
        var request = CaptureProofingScope();
        var disabled = State.DisabledProofingRules.ToArray();
        var excluded = State.DisabledProofingLanguages.ToArray();
        var language = request.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var settings = new ProofingSettings( CheckSpelling: false, CheckGrammar: false, CheckTypography: false );
        var findings = await Task.Run( () => request.Sources.SelectMany( source =>
            {
                var scanned = ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, settings, ct: work.Token );
                return source.Included( scanned, finding => finding.Range )
                    .Where( finding => finding.OcrArtifact is not null && !disabled.Any( rule => rule.Blocks( finding ) ) && !ProofingLanguages.Excludes( excluded, finding ) )
                    .Select( finding => ( finding.Path, Finding: new OcrFinding( finding.Range, finding.Evidence, finding.OcrArtifact!.Value ) ) );
            } ).ToArray(),
            work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var dialog = new OcrFindingsDialog( request.Label, findings );
        if ( await dialog.ShowDialog<DocumentLocation?>( this ).ConfigureAwait(false) is { } target && Current() )
        {
            if ( ContentUsesCode )
            {
                State.ViewFor( target.Side, target.Path ).Editor = EditorView.Code;
            }
            await OpenExplorerLocationAsync( target ).ConfigureAwait(false);
        }

        return;

        bool Current() => work.IsCurrent && CurrentProofingScope( request );
    } );
}
