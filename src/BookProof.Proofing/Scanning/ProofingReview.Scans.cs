namespace Vipl.BookProof.Proofing;

public sealed partial class ProofingReview
{
    public async Task CheckAsync( string command, LatestOperation.Ticket work )
    {
        if ( CaptureScope( command ) is not { } request )
            return;
        var settings = ProofingScanCommands.Settings( command, request.Session.Workspace.Proofing );
        var run = registry.Begin( FindingSource.Proofing, request.Input );
        try
        {
            var result = await ScanProofingAsync( request, settings, work.Token );
            if ( result is not { } completed || !IsCurrent( request, work ) )
                return;

            if ( Results.Publish( run, request, settings, completed.Findings, providers: completed.Providers ) )
            {
                await ShowAsync();
            }
        }
        catch ( Exception failure ) when ( failure is not OperationCanceledException )
        {
            registry.Fail( run );
            throw;
        }
        finally
        {
            registry.Cancel( run );
        }
    }

    private async Task<( List<ProofingDiagnostic> Findings, ProofingProviders Providers )?> ScanProofingAsync( ProofingScope request,
        ProofingSettings settings, CancellationToken ct )
    {
        using var progress = new ProofingRunDialog( request.Label, request.Sources.Length );
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource( ct, progress.Dismissed );
        var token = cancellation.Token;

        // Progress posts each count back to the UI thread that creates it, so the worker never touches the dialog.
        IProgress<int> reporter = new Progress<int>( progress.Report );
        var showing = host.ShowAsync<object?>( progress );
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
        new( settings.CheckSpelling ? dictionaries.Load( ct ) : null );

    public Task CheckLiveAsync( EditingSession session, Book book, SourceBuffer buffer, string text, LatestOperation operation,
        int delay, Func<bool> current )
    {
        var settings = session.Workspace.Proofing;
        var version = session.ChangeVersion;
        var baseline = buffer.Baseline;
        var exclusions = session.Workspace.ProofingExclusions.Where( item => item.Path == buffer.Path ).ToArray();
        var language = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        return operation.RunAsync( async work =>
        {
            // A cancelled or outdated pass is recorded as cancelled; the registry keeps the last published result.
            var run = registry.Begin( FindingSource.Proofing, new( session, book, version ) );
            try
            {
                await Task.Delay( delay, work.Token );
                var scanned = await Task.Run( () => Inspect( work.Token ), work.Token );
                if ( work.IsCurrent && ReferenceEquals( session, host.Current ) && session.Workspace.Proofing.Live && session.ChangeVersion == version && current() && session.Workspace.ActivePath == buffer.Path &&
                    session.Workspace.OpenDocumentPathsFor( BookSide.Revision, book ).Contains( buffer.Path ) )
                {
                    var request = new ProofingScope( session, book, version, ProofingScopeKind.Section, buffer.Path, null,
                        [ scanned.Source ], ProofingText.LiveProofingChangedSource );
                    Results.Publish( run, request, settings, scanned.Findings, live: true, providers: scanned.Providers );
                }
            }
            finally
            {
                registry.Cancel( run );
            }
        } );

        ( ScopedProofingSource Source, ProofingDiagnostic[] Findings, ProofingProviders Providers ) Inspect( CancellationToken ct )
        {
            var range = ProofingRun.ChangedScope( baseline, text, ct );
            var source = new ScopedProofingSource( buffer.Path, text, range.Offset, range.Offset + range.Length, exclusions );
            var providers = LoadProofingProviders( settings, ct );
            return ( source, [ .. source.Inspect( language, settings, providers, ct ) ], providers );
        }
    }

    public async Task ReviewOcrAsync( LatestOperation.Ticket work )
    {
        if ( CaptureScope( ProofingScanCommands.Ocr ) is not { } request )
            return;
        var disabled = request.Session.Workspace.DisabledProofingRules.ToArray();
        var excluded = request.Session.Workspace.DisabledProofingLanguages.ToArray();
        var scan = request.Scan;
        var findings = await Task.Run( () => scan.InspectOcr( disabled, excluded, work.Token ), work.Token );
        if ( !IsCurrent( request, work ) )
            return;
        var dialog = new OcrFindingsDialog( request.Label, findings );
        if ( await host.ShowAsync<DocumentLocation?>( dialog ) is { } target && IsCurrent( request, work ) )
        {
            await host.RevealAsync( target );
        }
    }

    public async Task CleanUpLigaturesAsync( LatestOperation.Ticket work )
    {
        if ( CaptureScope( ProofingScanCommands.Ligatures ) is not { } request )
            return;
        var scan = request.Scan;
        var previews = await Task.Run( () => scan.PreviewLigatures( work.Token ), work.Token );
        if ( !IsCurrent( request, work ) )
            return;
        var dialog = new ScopedLigaturesDialog( request.Label, previews );
        if ( await host.ShowAsync<SourceFileTransformation[]?>( dialog ) is not { Length: > 0 } accepted )
            return;
        if ( !IsCurrent( request, work ) )
        {
            host.Report( ControlsText.TypographyContextChanged );
            return;
        }
        await request.Session.ApplySourceTransformationsAsync( accepted, work.Token );
        await host.RefreshAfterDraftEditAsync();
        host.Report( ControlsText.Format( ControlsText.TypographyApplied, accepted.Sum( file => file.Stages.Sum( preview => preview.Changes.Count ) ) ) );
    }

    public Task FindMixedScriptsAsync() => FindAsync( ProofingScanCommands.MixedScripts, ScriptDiagnostics.Inspect, ( findings, scope ) => new ScriptFindingsDialog( findings, scope ) );

    public Task FindRepeatedPassagesAsync() => FindAsync( ProofingScanCommands.RepeatedPassages, RepeatedText.Inspect, ( findings, scope ) => new RepeatedTextDialog( findings, scope ) );

    /// <summary>Lists the findings in the selected text, or in the whole chapter without a selection, and opens the chosen one.</summary>
    private Task FindAsync<T>( string command, Func<string, int, int, CancellationToken, ImmutableArray<T>> inspect, Func<ImmutableArray<T>, string, DialogView> list ) =>
        host.RunAtSelectionAsync( command,
            async edit =>
    {
        var ( start, end, scope ) = edit.Anchor == edit.Active
            ? ( 0, edit.Text.Length, ControlsText.OptimizationCurrentHtml )
            : ( edit.Anchor, edit.Active, ControlsText.OptimizationSelection );
        var findings = await Task.Run( () => inspect( edit.Text, start, end, edit.Cancellation ), edit.Cancellation );
        if ( edit.IsCurrent && await host.ShowAsync<SourceTextRange?>( list( findings, scope ) ) is { } target && edit.IsCurrent )
        {
            await host.RevealAsync( new DocumentLocation( edit.Buffer.Side, edit.Buffer.Path )
            {
                SourceOffset = target.Offset
            } );
        }
    } );

    private ProofingScope? CaptureScope( string command ) =>
        host.Refused( command ) || host.Current is not { } session ? null : scopes.Capture( session, host.CaptureSelection, host.ReadRevision );

    private bool IsCurrent( ProofingScope request, LatestOperation.Ticket work ) =>
        work.IsCurrent && host.Current is { } session && scopes.IsCurrent( request, session, host.EditingUnavailable );
}
