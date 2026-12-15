namespace Vipl.BookProof.Review;

public sealed record ReviewBatchRequest( ReviewBatchPreview Preview, string Filters, int PendingDrafts );

/// <summary>Shows the exact visible scope, per-file counts and the Undo policy before recording review decisions.</summary>
public sealed class ReviewBatchDialog : DialogView
{
    public ReviewBatchDialog( ReviewBatchRequest request )
    {
        var preview = request.Preview;
        Classes.Add( StudioClasses.ReviewBatchDialog );
        Title = ReviewText.ReviewBatchTitle;
        var files = Forms.Register( "ReviewBatchFiles",
            new ListBox
            {
                ItemsSource = preview.Files.Select( file => ControlsText.Format( ReviewText.ReviewBatchFile,
                    FileCaption( file.File ), file.Changes, file.NewDecisions ) ).ToArray()
            },
            ReviewText.ReviewBatchFiles );
        var accept = Forms.Register( "ReviewBatchAccept", new Button
        {
            Content = ReviewText.AcceptPreviewedRevisionChanges,
            IsEnabled = preview.NewDecisions > 0,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        }, ReviewText.AcceptPreviewedRevisionChanges );
        accept.Click += ( _, _ ) => Close( true );
        Content = Forms.PreviewForm(
            [
                DialogTitle( ReviewText.ReviewBatchTitle ),
                Forms.Register( "ReviewBatchScope",
                    WrappedText( preview.Scope switch
                {
                    ReviewBatchScope.SelectedFile => ControlsText.Format( ReviewText.ReviewBatchSelectedFile, FileCaption( preview.File ) ),
                    ReviewBatchScope.WholeBook => ReviewText.ReviewBatchWholeBook,
                    ReviewBatchScope.SelectedChanges => ReviewText.ReviewBatchSelectedChanges,
                    _ => ReviewText.ReviewBatchVisibleQueue
                } ) ),
                Forms.Register( "ReviewBatchCounts",
                    WrappedText( ControlsText.Format( ReviewText.ReviewBatchCounts, preview.Targets.Length,
                        preview.NewDecisions, preview.Targets.Length - preview.NewDecisions, preview.Files.Length, preview.ExcludedChanges ) ) ),
                WrappedText( request.Filters ),
                WrappedText( ReviewText.ReviewBatchHelp ),
                WrappedText( ControlsText.Format( ReviewText.ReviewBatchDrafts, request.PendingDrafts ) )
            ],
            accept,
            files );
    }

    private static string FileCaption( ComparedFile? file ) => file is null ? ReviewText.ChangeUnknownResource :
        ControlsText.Format( ReviewText.ChangeFileCaption, file.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, file.Path );
}
