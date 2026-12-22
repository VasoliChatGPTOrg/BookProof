namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReviewSession? Decisions => SessionParticipants?.Find<ReviewSession>();

    private ReviewWorkflow? _reviewWorkflow;

    private ReviewWorkflow ReviewActions => _reviewWorkflow ??= new( new ReviewHost( this ), UiText.Lookup );

    private sealed class ReviewHost( StudioWindow window ) : FeatureHost( window ), IReviewWorkspaceHost
    {
        public ReviewSession? Decisions => Window.Decisions;

        public TextChange? Focus => Window._liveChange;

        public bool Current => Window._analysis.IsComparisonCurrent( Session.Project );

        public ChangesPanel Changes => Window._navigation.Changes;

        public CorrectionPanel Correction => Window._correction;

        public Task<bool> ConfirmAsync( ReviewBatchRequest request ) => Window.Dialogs.ReviewBatchAsync( Window, request );

        public IDisposable LockInput() => Window._inputGate.Lock( Correction.After, Changes );

        public void UpdateAvailability()
        {
            Window.UpdateFileCommands();
            Window.UpdateReviewCommandAvailability();
        }

        public void Refilter( bool selectFirst ) => Window.FilterLiveChanges( selectFirst );

        public void UpdateFiles() => Window.UpdateFileCommands();

        public void RefreshCommands( ImmutableArray<string> ids ) => Window.UpdateCommandAvailability( ids );

        public void RefreshDecisions()
        {
            Window.FilterLiveChanges();
            Window.UpdateLiveCorrection();
            Window.UpdateFileCommands();
        }

        public Task RefreshDocumentAsync() => Window.RefreshAfterStructureChangeAsync();

        public Task RevealAsync( bool reselect )
        {
            if ( reselect )
            {
                Window.QueueSelectedChange();
            }
            return Window.SelectedChangeTask;
        }
    }

    private void UpdateReviewCommandAvailability() => _reviewWorkflow?.RefreshAvailability();
}
