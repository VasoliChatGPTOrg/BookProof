using Avalonia.Threading;
using BookProof.App.Dialogs.Proofing;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task RunProofingAsync() => RunProofingAsync( "proof-check", settings => settings );

    private Task RunTypographyProofingAsync() => RunSingleProofingProviderAsync( "proof-typography", ProofingDiagnosticKind.Typography );

    private Task RunGrammarProofingAsync() => RunSingleProofingProviderAsync( "proof-grammar", ProofingDiagnosticKind.Grammar );

    private Task RunSingleProofingProviderAsync( string command, ProofingDiagnosticKind kind ) => RunProofingAsync( command, settings => settings with
    {
        CheckOcr = false,
        CheckSpelling = false,
        CheckGrammar = kind == ProofingDiagnosticKind.Grammar,
        CheckTypography = kind == ProofingDiagnosticKind.Typography
    } );

    private Task RunProofingAsync( string command, Func<ProofingSettings, ProofingSettings> configure ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var request = CaptureProofingScope();
        var settings = configure( State.Proofing );
        var unsupported = new SortedSet<string>( StringComparer.OrdinalIgnoreCase );
        var findings = await ScanProofingAsync( request, settings, unsupported, work.Token );
        if ( findings is null || !work.IsCurrent || !CurrentProofingScope( request ) )
            return;
        SetProofingResults( request, settings, findings, grammarUnsupported: unsupported );
        await ShowProofingIssuesAsync();
    } );

    private async Task<List<ProofingDiagnostic>?> ScanProofingAsync( ProofingScope request, ProofingSettings settings, ISet<string> unsupported, CancellationToken ct )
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
                var inspected = ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, settings, token, unsupported );
                findings.AddRange( source.Included( inspected, finding => finding.Range ) );
                var count = ++ completed;
                Dispatcher.UIThread.Post( () => progress.Report( count ) );
            }
            token.ThrowIfCancellationRequested();
            return findings;
        }
    }
}
