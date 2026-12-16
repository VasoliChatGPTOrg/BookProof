namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReviewWorkflow? _reviewWorkflow;
    private ReviewWorkflow ReviewActions => _reviewWorkflow ??= new( new ReviewHost( this ), UiText.Lookup );

    private sealed class ReviewHost( StudioWindow window ) : IReviewWorkspaceHost
    {
        public EditingSession Session => window.Session;
        public ReviewSession? Decisions => window.Decisions;
        public Comparison? Comparison => window.LiveComparison;
        public TextChange? Focus => window._liveChange;
        public bool Current => window._analysis.IsComparisonCurrent( Session.Project );
        public bool Closed => window._closed;
        public ChangesPanel Changes => window._navigation.Changes;
        public CorrectionPanel Correction => window._correction;

        public Task<bool> ConfirmAsync( ReviewBatchRequest request ) => window.Dialogs.ReviewBatchAsync( window, request );

        public IDisposable LockInput() => window._inputGate.Lock( Correction.After, Changes );

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public void UpdateAvailability()
        {
            window.UpdateFileCommands();
            window.UpdateReviewCommandAvailability();
        }

        public void Refilter() => window.FilterLiveChanges();

        public void RefreshDecisions()
        {
            window.FilterLiveChanges();
            window.UpdateLiveCorrection();
            window.UpdateFileCommands();
        }

        public Task RefreshDocumentAsync() => window.RefreshAfterStructureChangeAsync();

        public Task RevealAsync( bool reselect )
        {
            if ( !reselect )
                return window.RevealQueueSelectionAsync();
            window.QueueSelectedChange();
            return window.SelectedChangeTask;
        }
    }

    private Task RevealQueueSelectionAsync()
    {
        var list = _navigation.Changes.Results;
        if ( list.SelectedItem is not null )
        {
            list.ScrollIntoView( list.SelectedItem );
        }
        return SelectedChangeTask;
    }

    private void UpdateReviewCommandAvailability()
    {
        UpdateCommandAvailability( _changeNavigationCommands );
        UpdateCommandAvailability( _decisionCommands );
    }
}
