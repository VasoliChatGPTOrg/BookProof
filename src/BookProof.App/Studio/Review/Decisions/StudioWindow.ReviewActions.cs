namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReviewSession? Decisions => SessionParticipants?.Find<ReviewSession>();

    private ReviewWorkflow ReviewActions => field ??= _owned.Add( new ReviewWorkflow( new ReviewHost( this ), _names, UiText.Lookup, UpdateCompareScopeControls ) );

    private sealed class ReviewHost( StudioWindow window ) : FeatureHost( window ), IReviewWorkspaceHost
    {
        public ReviewSession? Decisions => Window.Decisions;

        public ReviewAnalysis Analysis => Window._analysis;

        public ChangesPanel Changes => Window._navigation.Changes;

        SuppressionScope IReviewWorkspaceHost.Rendering => Window._rendering;

        public string? DraftSummary => Window.CurrentDraftReview is { } preview ? ValidationStatusText.DraftSummary( preview ) : null;

        public Button Command( string id, string label, string icon, bool primary ) => Window.Cmd( id, label, icon, primary );

        public string? Shortcut( string id ) => StudioCommandCatalog.Find( id )?.Shortcut?.ToString();

        public Task<bool> ConfirmAsync( ReviewBatchRequest request ) => Window.Dialogs.ReviewBatchAsync( Window, request );

        public IDisposable LockInput( params Control[] controls ) => Window._inputGate.Lock( controls );

        public void Announce( string message ) => Window.Announcer.Announce( AnnouncementTopic.Selection, message );

        public ( PdfVerification? Current, bool Stale ) ReadVerification()
        {
            Window.PdfPages.UpdatePdfVerificationControls();
            var current = Window.PdfPages.CurrentPdfVerification();
            return ( current, current is null && Window.PdfPages.HasStalePdfVerification() );
        }

        public void ShowDetails( string? details ) => Window._inspector.ShowChange( details );

        public void UpdateFiles() => Window.UpdateFileCommands();

        public void RefreshCommands( ImmutableArray<string> ids ) => Window.UpdateCommandAvailability( ids );

        public void Navigate() => Window.QueueSelectedChange();

        public Task RevealAsync( bool reselect )
        {
            if ( reselect )
            {
                Navigate();
            }
            return Window.SelectedChangeTask;
        }
    }
}
