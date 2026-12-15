using Avalonia.Layout;
using Vipl.BookProof.Review.Localization;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void ReviewBatchChecks()
    {
        Test( "Batch preview reports only filtered files and cancellation changes no decisions or history",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "book.xhtml";
            Dispatcher.UIThread.RunJobs();
            var inspected = false;
            studio.DialogAnswers.ReviewBatch = request =>
            {
                inspected = true;
                Check( request.Preview.Targets.Length == 1 && request.Preview.ExcludedChanges == 1, "Preview counts widened the text-filter scope" );
                Check( request.Preview.Files.Single().File?.Path == "book.xhtml", "A hidden file entered the preview" );
                Check( request.Filters.Contains( "book.xhtml", StringComparison.Ordinal ), "The preview omitted its active search filter" );
                return Task.FromResult( false );
            };
            Execute( studio, "accept-visible" );
            Check( inspected && studio.Session.Project.Reviewed.Count == 0 && !studio.Session.CanUndo, "Cancellation recorded decisions or history" );
            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "no matching XHTML path";
            Dispatcher.UIThread.RunJobs();
            studio.DialogAnswers.ReviewBatch = request =>
            {
                var preview = request.Preview;
                Check( preview is { Scope: ReviewBatchScope.WholeBook, Targets.Length: 2, ExcludedChanges: 0 } );
                Check( preview.Files.Select( file => file.File?.Path ).ToHashSet().SetEquals( [ "book.xhtml", "second.xhtml" ] ) );
                return Task.FromResult( true );
            };
            Execute( studio, "batch-whole-book" );
            Check( studio.Session.Project.Reviewed.Count == 2 );
            Execute( studio, "undo" );
            Check( studio.Session.Project.Reviewed.Count == 0 );
        } );

        Test( "Accepting visible file hunks is one decision Undo and Redo without replacing either book",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "book.xhtml";
            Dispatcher.UIThread.RunJobs();
            var selected = ( TextChange ) Find<ListBox>( studio, "StudioChanges" ).SelectedItem!;
            var originalBytes = Snapshot( original );
            var revisionBytes = Snapshot( revision );
            studio.DialogAnswers.ReviewBatch = request =>
            {
                Check( request.Preview is { Scope: ReviewBatchScope.SelectedFile, File.Path: "book.xhtml" }, "The selected-file preview named another scope" );
                return Task.FromResult( true );
            };
            Execute( studio, "accept-file" );
            Check( studio.Session.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "The file action accepted a hidden file" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.Reviewed.Count == 0 && studio.Session.CanRedo, "One Undo did not restore the batch decisions" );
            Execute( studio, "redo" );
            Check( studio.Session.Project.Reviewed.SetEquals( [ selected.Fingerprint ] ), "Redo lost the batch scope" );
            Check( ReferenceEquals( original, studio.Session.Project.Before ) && ReferenceEquals( revision, studio.Session.Project.After ), "Review-only history replaced a source book" );
            Check( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Review-only history wrote source bytes" );
            studio.CloseTestSession();
        } );

        Test( "A changed batch filter invalidates approval and a pending correction cannot be discarded by a batch",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            studio.DialogAnswers.ReviewBatch = _ =>
            {
                Find<TextBox>( studio, "StudioChangeSearch" ).Text = "second.xhtml";
                return Task.FromResult( true );
            };
            Execute( studio, "accept-visible" );
            Check( studio.Session.Project.Reviewed.Count == 0 && !studio.Session.CanUndo, "Stale approval recorded another scope" );
            Check( studio.GlobalStatus.Text == UiText.ReviewBatchChanged, "The changed scope did not explain why approval was refused" );
            var correction = Find<TextBox>( studio, "StudioAfterChange" );
            correction.Text = "pending correction";
            var called = false;
            studio.DialogAnswers.ReviewBatch = _ =>
            {
                called = true;
                return Task.FromResult( true );
            };
            Execute( studio, "accept-visible" );
            Check( !called && correction.Text == "pending correction", "Batch acceptance discarded the unapplied correction" );
            Check( studio.GlobalStatus.Text == UiText.ReviewBatchPendingCorrection, "The pending-correction policy was not explained" );
        } );

        Test( "Committed batch review excludes and preserves invalid source drafts",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            var buffer = AppendToDraft( studio, "book.xhtml", "<broken>" );
            var draft = buffer.Draft;
            studio.DialogAnswers.ReviewBatch = request =>
            {
                Check( request.PendingDrafts == 1, "The preview hid its excluded source draft" );
                return Task.FromResult( true );
            };
            Execute( studio, "accept-visible" );
            Check( buffer.Draft == draft && buffer.Error is not null, "Batch acceptance applied or discarded an invalid draft" );
            Check( studio.Session.Project.Reviewed.Count == 2 && ReferenceEquals( revision, studio.Session.Project.After ), "A committed decision batch changed source content" );
            studio.CloseTestSession();
        } );

        Test( "The native batch preview localizes scope counts and Undo help and disables an already reviewed batch",
            () =>
        {
            var culture = CultureInfo.CurrentUICulture;
            try
            {
                foreach ( var language in new[] { "en", "sr-Latn" } )
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                    var ( original, revision ) = ReviewBooks();
                    var studio = OpenComparison( original, revision );
                    var comparison = ComparisonEngine.Compare( original, revision, studio.Session.Project.Options );
                    var preview = studio.Session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue );
                    var dialog = Track( new DialogViewWindow( new ReviewBatchDialog( new( preview, ReviewText.AllChangesFilter, 0 ) ) )
                    {
                        Width = 680
                    } );
                    var result = dialog.ShowDialog<bool?>( studio );
                    Check( Find<TextBlock>( dialog, "ReviewBatchCounts" ).Text == UiText.Format( ReviewText.ReviewBatchCounts, 2, 2, 0, 2, 0 ), "The native counts did not follow the interface language" );
                    Check( Find<ListBox>( dialog, "ReviewBatchFiles" ).ItemCount == 2, "The preview omitted a file" );
                    var ( actions, buttons ) = ShellActions( dialog );
                    Check( actions.HorizontalAlignment == HorizontalAlignment.Right && buttons[ ^ 1 ].Name == "ReviewBatchAccept" && buttons[ ^ 2 ].IsCancel,
                        "The batch preview does not end with Cancel and its approval at the right" );
                    foreach ( var theme in new[] { AppearancePreference.Light, AppearancePreference.Dark } )
                    {
                        StudioAppearance.Show( theme );
                        Dispatcher.UIThread.RunJobs();
                        dialog.UpdateLayout();
                        using var frame = dialog.CaptureRenderedFrame();
                        Check( frame is not null && dialog.Width == 680, "The themed batch preview ignored its explicit geometry" );
                    }

                    Find<Button>( dialog, "ReviewBatchAccept" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                    Pump( result );
                    Check( result.GetAwaiter().GetResult() == true, "The batch preview did not return explicit approval" );
                    foreach ( var change in comparison.Changes )
                    {
                        studio.Session.MarkReviewed( change, true );
                    }

                    var reviewed = studio.Session.PreviewAcceptBatch( comparison, comparison.Changes, ReviewBatchScope.VisibleQueue );
                    var disabled = TrackView( new ReviewBatchDialog( new( reviewed, ReviewText.AllChangesFilter, 0 ) ) );
                    var closed = disabled.ShowDialog<bool?>( studio );
                    Check( !Find<Button>( disabled, "ReviewBatchAccept" ).IsEnabled, "An already reviewed batch offered another transaction" );
                    disabled.Close( null );
                    Pump( closed );
                    studio.CloseTestSession();
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = culture;
                StudioAppearance.Show( AppearancePreference.Light );
            }
        } );

        // #324, #646 and #648. A pending queue can lose a skipped item even if its filter name and query are unchanged.
        Test( "A stale visible review preview cannot accept a newly skipped change", StaleVisibleQueue );
    }

    private void StaleVisibleQueue()
    {
        var books = ReviewBooks();
        var studio = OpenComparison( books.Original, books.Revision );
        var filter = Find<ComboBox>( studio, "StudioReviewFilter" );
        filter.SelectedIndex = 1;
        var changes = Find<ListBox>( studio, "StudioChanges" );
        Check( changes.ItemCount == 2 );
        var skipped = changes.Items.OfType<TextChange>().Last().Fingerprint;
        var asked = false;
        studio.DialogAnswers.ReviewBatch = request =>
        {
            asked = true;
            Check( request.Preview.Targets.Length == 2 );
            studio.State.SkippedChanges.Add( skipped );
            filter.SelectedIndex = 0;
            filter.SelectedIndex = 1;
            Check( changes.ItemCount == 1 );
            return Task.FromResult( true );
        };
        Execute( studio, "accept-visible" );
        Check( asked && studio.Session.Project.Reviewed.Count == 0 );
        Check( studio.State.SkippedChanges.Contains( skipped ) && !studio.Session.CanUndo );
        Check( studio.GlobalStatus.Text == UiText.ReviewBatchChanged );
    }
}
