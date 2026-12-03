using Avalonia.Threading;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task RunProofingAsync() => RunProofingAsync( "proof-check", settings => settings );

    private Task RunTypographyProofingAsync() => RunSingleProofingProviderAsync( "proof-typography", ProofingDiagnosticKind.Typography );

    private Task RunGrammarProofingAsync() => RunSingleProofingProviderAsync( "proof-grammar", ProofingDiagnosticKind.Grammar );

    private Task RunSpellingProofingAsync() => RunSingleProofingProviderAsync( "proof-spelling", ProofingDiagnosticKind.Spelling );

    private Task RunSingleProofingProviderAsync( string command, ProofingDiagnosticKind kind ) => RunProofingAsync( command, settings => settings with
    {
        CheckOcr = false,
        CheckSpelling = kind == ProofingDiagnosticKind.Spelling,
        CheckGrammar = kind == ProofingDiagnosticKind.Grammar,
        CheckTypography = kind == ProofingDiagnosticKind.Typography
    } );

    private Task RunProofingAsync( string command, Func<ProofingSettings, ProofingSettings> configure ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var request = CaptureProofingScope();
        var settings = configure( State.Proofing );
        var result = await ScanProofingAsync( request, settings, work.Token );
        if ( result is null || !work.IsCurrent || !CurrentProofingScope( request ) )
            return;
        SetProofingResults( request, settings, result.Value.Findings, providers: result.Value.Providers );
        await ShowProofingIssuesAsync();
    } );

    private async Task<( List<ProofingDiagnostic> Findings, ProofingProviders Providers )?> ScanProofingAsync( ProofingScope request,
        ProofingSettings settings, CancellationToken ct )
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

        ( List<ProofingDiagnostic>, ProofingProviders ) Scan()
        {
            var providers = LoadProofingProviders( settings, token );
            var findings = new List<ProofingDiagnostic>();
            var completed = 0;
            foreach ( var source in request.Sources )
            {
                token.ThrowIfCancellationRequested();
                var inspected = ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, settings, token, providers );
                findings.AddRange( source.Included( inspected, finding => finding.Range ) );
                var count = ++ completed;
                Dispatcher.UIThread.Post( () => progress.Report( count ) );
            }
            token.ThrowIfCancellationRequested();
            return ( findings, providers );
        }
    }

    private ProofingProviders LoadProofingProviders( ProofingSettings settings, CancellationToken ct ) =>
        new( settings.CheckSpelling ? _runtime.SpellingDictionaries.Load( ct ) : null );
}
