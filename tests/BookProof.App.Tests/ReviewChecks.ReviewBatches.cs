using Avalonia.Layout;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    [ AvaloniaFact( DisplayName = "Batch preview reports only filtered files and cancellation changes no decisions or history" ) ]
    public void BatchPreviewReportsOnlyFilteredFiles()
    {
        var ( studio, _, _ ) = OpenReviewComparison();
        SearchChanges( studio, "book.xhtml" );
        var inspected = false;
        studio.DialogAnswers.ReviewBatch = request =>
        {
            inspected = true;
            Assert.True( request.Preview.Targets.Length == 1 && request.Preview.ExcludedChanges == 1, "Preview counts widened the text-filter scope" );
            Assert.True( request.Preview.Files.Single().File?.Path == "book.xhtml", "A hidden file entered the preview" );
            Assert.True( request.Filters.Contains( "book.xhtml", StringComparison.Ordinal ), "The preview omitted its active search filter" );
            return Task.FromResult( false );
        };
        Execute( studio, "accept-visible" );
        Assert.True( inspected && studio.Session.Project.Reviewed.Count == 0 && !studio.Session.CanUndo, "Cancellation recorded decisions or history" );
        SearchChanges( studio, "no matching XHTML path" );
        studio.DialogAnswers.ReviewBatch = request =>
        {
            var preview = request.Preview;
            Assert.True( preview is { Scope: ReviewBatchScope.WholeBook, Targets.Length: 2, ExcludedChanges: 0 } );
            Assert.True( preview.Files.Select( file => file.File?.Path ).ToHashSet().SetEquals( [ "book.xhtml", "second.xhtml" ] ) );
            return Task.FromResult( true );
        };
        Execute( studio, "batch-whole-book" );
        Assert.Equal( 2, studio.Session.Project.Reviewed.Count );
        Execute( studio, "undo" );
        Assert.Empty( studio.Session.Project.Reviewed );
    }

    [ AvaloniaFact( DisplayName = "Accepting visible file hunks is one decision Undo and Redo without replacing either book" ) ]
    public void AcceptingVisibleFileHunksIsOneDecisionUndo()
    {
        var ( studio, original, revision ) = OpenReviewComparison();
        SearchChanges( studio, "book.xhtml" );
        var selected = ( TextChange ) Find<ListBox>( studio, "StudioChanges" ).SelectedItem!;
        var originalBytes = Snapshot( original );
        var revisionBytes = Snapshot( revision );
        Assert.True( ApproveBatch( studio, "accept-file" ).Preview is { Scope: ReviewBatchScope.SelectedFile, File.Path: "book.xhtml" }, "The selected-file preview named another scope" );
        Assert.True( studio.Session.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "The file action accepted a hidden file" );
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.Reviewed.Count == 0 && studio.Session.CanRedo, "One Undo did not restore the batch decisions" );
        Execute( studio, "redo" );
        Assert.True( studio.Session.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "Redo lost the batch scope" );
        Assert.True( ReferenceEquals( original, studio.Session.Project.Before ) && ReferenceEquals( revision, studio.Session.Project.After ), "Review-only history replaced a source book" );
        Assert.True( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Review-only history wrote source bytes" );
    }

    [ AvaloniaFact( DisplayName = "A changed batch filter invalidates approval and a pending correction cannot be discarded by a batch" ) ]
    public void ChangedBatchFilterInvalidatesApproval()
    {
        var ( studio, _, _ ) = OpenReviewComparison();
        studio.DialogAnswers.ReviewBatch = _ =>
        {
            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "second.xhtml";
            return Task.FromResult( true );
        };
        Execute( studio, "accept-visible" );
        Assert.True( studio.Session.Project.Reviewed.Count == 0 && !studio.Session.CanUndo, "Stale approval recorded another scope" );
        Assert.True( studio.GlobalStatus.Text == ReviewText.ReviewBatchChanged, "The changed scope did not explain why approval was refused" );
        var correction = Find<TextBox>( studio, "StudioAfterChange" );
        correction.Text = "pending correction";
        var called = false;
        studio.DialogAnswers.ReviewBatch = _ =>
        {
            called = true;
            return Task.FromResult( true );
        };
        Execute( studio, "accept-visible" );
        Assert.True( !called && correction.Text == "pending correction", "Batch acceptance discarded the unapplied correction" );
        Assert.True( studio.GlobalStatus.Text == ReviewText.ReviewBatchPendingCorrection, "The pending-correction policy was not explained" );
    }

    [ AvaloniaFact( DisplayName = "Committed batch review excludes and preserves invalid source drafts" ) ]
    public void CommittedBatchReviewKeepsInvalidDrafts()
    {
        var ( studio, _, revision ) = OpenReviewComparison();
        var buffer = AppendToDraft( studio, "book.xhtml", "<broken>" );
        var draft = buffer.Draft;
        Assert.True( ApproveBatch( studio, "accept-visible" ).PendingDrafts == 1, "The preview hid its excluded source draft" );
        Assert.True( buffer.Draft == draft && buffer.Error is not null, "Batch acceptance applied or discarded an invalid draft" );
        Assert.True( studio.Session.Project.Reviewed.Count == 2 && ReferenceEquals( revision, studio.Session.Project.After ), "A committed decision batch changed source content" );
    }

    [ AvaloniaFact( DisplayName = "The native batch preview localizes scope counts and Undo help and disables an already reviewed batch" ) ]
    public void NativeBatchPreviewLocalizesScopeCounts()
    {
        InEnglishAndSerbian( () =>
        {
            var ( studio, original, revision ) = OpenReviewComparison();
            var comparison = ComparisonEngine.Compare( original, revision, studio.Session.Project.Options );
            var preview = studio.Session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue );
            var dialog = Track( new DialogViewWindow( new ReviewBatchDialog( new( preview, ReviewText.AllChangesFilter, 0 ) ) )
            {
                Width = 680
            } );
            var result = dialog.ShowDialog<bool?>( studio );
            Assert.True( Find<TextBlock>( dialog, "ReviewBatchCounts" ).Text == UiText.Format( ReviewText.ReviewBatchCounts, 2, 2, 0, 2, 0 ), "The native counts did not follow the interface language" );
            Assert.True( Find<ListBox>( dialog, "ReviewBatchFiles" ).ItemCount == 2, "The preview omitted a file" );
            var ( actions, buttons ) = ShellActions( dialog );
            Assert.True( actions.HorizontalAlignment == HorizontalAlignment.Right && buttons[ ^ 1 ].Name == "ReviewBatchAccept" && buttons[ ^ 2 ].IsCancel,
                "The batch preview does not end with Cancel and its approval at the right" );
            foreach ( var theme in LightAndDarkThemes )
            {
                using var frame = RenderInTheme( dialog, theme );
                Assert.True( frame is not null && dialog.Width == 680, "The themed batch preview ignored its explicit geometry" );
            }

            Find<Button>( dialog, "ReviewBatchAccept" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( result );
            Assert.True( result.GetAwaiter().GetResult(), "The batch preview did not return explicit approval" );
            foreach ( var change in comparison.Changes )
            {
                studio.Session.MarkReviewed( change, true );
            }

            var reviewed = studio.Session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue );
            var disabled = TrackView( new ReviewBatchDialog( new( reviewed, ReviewText.AllChangesFilter, 0 ) ) );
            var closed = disabled.ShowDialog<bool?>( studio );
            Assert.False( Find<Button>( disabled, "ReviewBatchAccept" ).IsEnabled, "An already reviewed batch offered another transaction" );
            disabled.Close( null );
            Pump( closed );
            studio.CloseTestSession();
        } );
    }

    // #324, #646 and #648. A pending queue can lose a skipped item even if its filter name and query are unchanged.
    [ AvaloniaFact( DisplayName = "A stale visible review preview cannot accept a newly skipped change" ) ]
    public void StaleVisibleQueue()
    {
        var books = ReviewBooks();
        var studio = OpenComparison( books.Original, books.Revision );
        var filter = Find<ComboBox>( studio, "StudioReviewFilter" );
        filter.SelectedIndex = 1;
        var changes = Find<ListBox>( studio, "StudioChanges" );
        Assert.Equal( 2, changes.ItemCount );
        var skipped = changes.Items.OfType<TextChange>().Last().Fingerprint;
        var asked = false;
        studio.DialogAnswers.ReviewBatch = request =>
        {
            asked = true;
            Assert.Equal( 2, request.Preview.Targets.Length );
            studio.State.SkippedChanges.Add( skipped );
            filter.SelectedIndex = 0;
            filter.SelectedIndex = 1;
            Assert.Equal( 1, changes.ItemCount );
            return Task.FromResult( true );
        };
        Execute( studio, "accept-visible" );
        Assert.True( asked && studio.Session.Project.Reviewed.Count == 0 );
        Assert.True( studio.State.SkippedChanges.Contains( skipped ) && !studio.Session.CanUndo );
        Assert.True( studio.GlobalStatus.Text == ReviewText.ReviewBatchChanged );
    }

    /// <summary>Approves the batch that a command offers and returns what its preview showed.</summary>
    private static ReviewBatchRequest ApproveBatch( StudioWindow studio, string command )
    {
        var approving = new AskedDialog<ReviewBatchRequest>();
        studio.DialogAnswers.ReviewBatch = request => approving.Answer( request, true );
        Execute( studio, command );
        return approving.Request;
    }
}
