using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by StopLiveProofing.
    private readonly LatestOperation _liveProofing = new();

    internal Task LiveProofingTask { get; private set; } = Task.CompletedTask;

    private void ClearLiveResults()
    {
        if ( ReviewIssues.Results.Live )
        {
            ClearProofingQueue();
        }
    }

    private void QueueLiveProofing()
    {
        _liveProofing.Cancel();
        LiveProofingTask = Task.CompletedTask;
        var settings = State.Proofing;
        if ( !settings.Live || !WritableHtmlSelected || PdfFocused || _closingDocument.Suppressed || ActiveBuffer is not { Error: null, ReadOnly: false } buffer ||
            Session.Project.After is not { IsEpub: true } book || !State.OpenDocumentPathsFor( BookSide.Revision, book ).Contains( buffer.Path ) )
            return;
        var snapshot = Selections.CaptureSource( buffer );
        LiveProofingTask = ReviewIssues.CheckLiveAsync( Session, book, buffer, snapshot.Text, _liveProofing, Options.Timing.DraftPreviewMilliseconds,
            () => Selections.OwnsSource( snapshot ) && snapshot.DraftUnchanged );
    }

    private void StopLiveProofing()
    {
        _liveProofing.Cancel();
        if ( !ReviewIssues.Results.Live )
            return;
        ClearProofingQueue();
    }

    private void UpdateLiveProofingStatus( int visible )
    {
        var status = ReviewActions.Correction.ProofingStatus;
        status.IsVisible = State.Proofing.Live;
        status.Text = ActiveBuffer?.Error is not null ? ProofingText.LiveProofingInvalidDraft
            : CurrentProofingQueue is not null ? UiText.Format( ProofingText.ProofingRunCount, visible ) : ProofingText.LiveProofingWaiting;
    }
}
