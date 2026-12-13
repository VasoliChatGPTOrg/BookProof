using Vipl.BookProof.App.Dialogs.Proofing;
using Vipl.BookProof.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterProofingScans()
    {
        ProofingScanCommands commands = new( () => ActiveProofing, () => CurrentProofingScopeKind, InlineFormattingUnavailable,
            ContentEditingUnavailable, UiText.Lookup );
        commands.Register( _commandRouter, RunProofingAsync, ShowOcrProofingAsync, PreviewProofingLigaturesAsync );
    }

    private Task RunProofingAsync( string command ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var request = CaptureProofingScope();
        var settings = ProofingScanCommands.Settings( command, State.Proofing );
        var run = Findings.Begin( FindingSource.Proofing, ProofingInput( request ) );
        try
        {
            var result = await ScanProofingAsync( request, settings, work.Token );
            if ( result is not { } completed || !work.IsCurrent || !CurrentProofingScope( request ) )
                return;

            if ( SetProofingResults( run, request, settings, completed.Findings, providers: completed.Providers ) )
            {
                await ShowProofingIssuesAsync();
            }
        }
        catch ( Exception failure ) when ( failure is not OperationCanceledException )
        {
            Findings.Fail( run );
            throw;
        }
        finally
        {
            Findings.Cancel( run );
        }
    } );

    private async Task<( List<ProofingDiagnostic> Findings, ProofingProviders Providers )?> ScanProofingAsync( ProofingScope request,
        ProofingSettings settings, CancellationToken ct )
    {
        using var progress = new ProofingRunDialog( request.Label, request.Sources.Length );
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource( ct, progress.Dismissed );
        var token = cancellation.Token;

        // Progress posts each count back to the UI thread that creates it, so the worker never touches the dialog.
        IProgress<int> reporter = new Progress<int>( progress.Report );
        var showing = progress.ShowDialog( this );
        var scan = request.Scan;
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
            progress.Finish();
            await showing;
        }

        ( List<ProofingDiagnostic>, ProofingProviders ) Scan()
        {
            var providers = LoadProofingProviders( settings, token );
            return ( scan.Inspect( settings, providers, reporter, token ), providers );
        }
    }

    private ProofingProviders LoadProofingProviders( ProofingSettings settings, CancellationToken ct ) =>
        new( settings.CheckSpelling ? _runtime.SpellingDictionaries.Load( ct ) : null );
}
