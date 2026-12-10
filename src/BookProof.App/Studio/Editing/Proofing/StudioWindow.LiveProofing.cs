namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by StopLiveProofing.
    private readonly LatestOperation _liveProofing = new();

    internal Task LiveProofingTask { get; private set; } = Task.CompletedTask;

    private void ToggleLiveProofing()
    {
        if ( CommandRefused( "proof-live" ) )
            return;
        State.Proofing = State.Proofing with
        {
            Live = !State.Proofing.Live
        };
        if ( !State.Proofing.Live && _proofingQueue?.Live == true )
        {
            ClearProofingQueue();
        }
        Session.Touch();
    }

    private void QueueLiveProofing()
    {
        _liveProofing.Cancel();
        LiveProofingTask = Task.CompletedTask;
        var settings = State.Proofing;
        if ( !settings.Live || !WritableHtmlSelected || PdfFocused || _closingDocument.Suppressed || ActiveBuffer is not { Error: null, ReadOnly: false } buffer ||
            Session.Project.After is not { IsEpub: true } book || !State.OpenDocumentPathsFor( BookSide.Revision, book ).Contains( buffer.Path ) )
            return;
        var snapshot = CaptureSource( buffer );
        var session = Session;
        var version = session.ChangeVersion;
        var baseline = buffer.Baseline;
        var exclusions = State.ProofingExclusions.Where( item => item.Path == buffer.Path ).ToArray();
        var language = book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        LiveProofingTask = _liveProofing.RunAsync( async work =>
        {
            // A cancelled or outdated pass is recorded as cancelled; the registry keeps the last published result.
            var run = Findings.Begin( FindingSource.Proofing, new( session, book, version ) );
            try
            {
                await Task.Delay( Options.Timing.DraftPreviewMilliseconds, work.Token );
                var scanned = await Task.Run( () => Inspect( work.Token ), work.Token );
                if ( work.IsCurrent && !_closed && State.Proofing.Live && ReferenceEquals( session, Session ) && session.ChangeVersion == version &&
                    OwnsSource( snapshot ) && snapshot.DraftUnchanged && State.ActivePath == buffer.Path &&
                    State.OpenDocumentPathsFor( BookSide.Revision, book ).Contains( buffer.Path ) )
                {
                    var request = new ProofingScope( session, book, version, ProofingScopeKind.Section, buffer.Path, null,
                        [ scanned.Source ], UiText.LiveProofingChangedSource );
                    SetProofingResults( run, request, settings, scanned.Findings, live: true, providers: scanned.Providers );
                }
            }
            finally
            {
                Findings.Cancel( run );
            }
        } );
        return;

        ( ScopedProofingSource Source, ProofingDiagnostic[] Findings, ProofingProviders Providers ) Inspect( CancellationToken ct )
        {
            var range = ProofingRun.ChangedScope( baseline, snapshot.Text, ct );
            var source = new ScopedProofingSource( buffer.Path, snapshot.Text, range.Offset, range.Offset + range.Length, exclusions );
            var providers = LoadProofingProviders( settings, ct );
            var findings = ProofingRun.Inspect( source.Path, source.Text, source.Anchor, source.Active, language, settings, providers, ct );
            return ( source, [ .. source.Included( findings, finding => finding.Range ) ], providers );
        }
    }

    private void StopLiveProofing()
    {
        _liveProofing.Cancel();
        if ( _proofingQueue?.Live != true )
            return;
        ClearProofingQueue();
    }

    private void UpdateLiveProofingStatus( int visible )
    {
        _correction.ProofingStatus.IsVisible = State.Proofing.Live;
        _correction.ProofingStatus.Text = ActiveBuffer?.Error is not null ? UiText.LiveProofingInvalidDraft
            : CurrentProofingQueue is not null ? UiText.Format( UiText.ProofingRunCount, visible ) : UiText.LiveProofingWaiting;
    }
}
