using Avalonia.Threading;
using BookProof.App.Dialogs.Proofing;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task RunProofingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "proof-check" ) )
            return;
        var request = CaptureProofingScope();
        var settings = State.Proofing;
        var findings = await ScanProofingAsync( request, settings, work.Token );
        if ( findings is null || !work.IsCurrent || !CurrentProofingScope( request ) )
            return;
        var results = new ProofingResultsDialog( request.Label, settings, findings );
        if ( await results.ShowDialog<DocumentLocation?>( this ) is { } location && work.IsCurrent && CurrentProofingScope( request ) )
        {
            await OpenExplorerLocationAsync( location );
        }
    } );

    private async Task<List<ProofingDiagnostic>?> ScanProofingAsync( ProofingScope request, ProofingSettings settings, CancellationToken ct )
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource( ct );
        var token = cancellation.Token;
        var progress = new ProofingRunDialog( request.Label, request.Sources.Length );
        var closing = false;
        progress.Closed += ( _, _ ) =>
        {
            if ( !closing )
            {
                cancellation.Cancel();
            }
        };
        var showing = progress.ShowDialog( this );
        var language = request.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        try
        {
            return await Task.Run( Scan, token );
        }
        catch ( OperationCanceledException ) when ( token.IsCancellationRequested )
        {
            return null;
        }
        finally
        {
            closing = true;
            if ( !showing.IsCompleted )
            {
                progress.Close();
            }
            await showing;
        }

        List<ProofingDiagnostic> Scan()
        {
            var findings = new List<ProofingDiagnostic>();
            var completed = 0;
            foreach ( var source in request.Sources )
            {
                token.ThrowIfCancellationRequested();
                findings.AddRange( ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, settings, token ) );
                var count = ++ completed;
                Dispatcher.UIThread.Post( () => progress.Report( count ) );
            }
            token.ThrowIfCancellationRequested();
            return findings;
        }
    }
}
