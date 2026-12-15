namespace Vipl.BookProof.App.Dialogs.Comparison;

internal sealed record ReviewBatchRequest( ReviewBatchPreview Preview, string Filters, int PendingDrafts );

/// <summary>Shows the exact visible scope, per-file counts and the Undo policy before recording review decisions.</summary>
internal sealed class ReviewBatchDialog : StudioDialog
{
    internal ReviewBatchDialog( ReviewBatchRequest request )
    {
        var preview = request.Preview;
        Classes.Add( StudioClasses.ReviewBatchDialog );
        Title = UiText.ReviewBatchTitle;
        var files = Register( "ReviewBatchFiles",
            new ListBox
            {
                ItemsSource = preview.Files.Select( file => UiText.Format( UiText.ReviewBatchFile,
                    FileCaption( file.File ), file.Changes, file.NewDecisions ) ).ToArray()
            },
            UiText.ReviewBatchFiles );
        var accept = Register( "ReviewBatchAccept", new Button
        {
            Content = UiText.AcceptPreviewedRevisionChanges,
            IsEnabled = preview.NewDecisions > 0,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        }, UiText.AcceptPreviewedRevisionChanges );
        accept.Click += ( _, _ ) => Close( true );
        Content = PreviewForm(
            [
                DialogTitle( UiText.ReviewBatchTitle ),
                Register( "ReviewBatchScope",
                    WrappedText( preview.Scope switch
                {
                    ReviewBatchScope.SelectedFile => UiText.Format( UiText.ReviewBatchSelectedFile, FileCaption( preview.File ) ),
                    ReviewBatchScope.WholeBook => UiText.ReviewBatchWholeBook,
                    ReviewBatchScope.SelectedChanges => UiText.ReviewBatchSelectedChanges,
                    _ => UiText.ReviewBatchVisibleQueue
                } ) ),
                Register( "ReviewBatchCounts",
                    WrappedText( UiText.Format( UiText.ReviewBatchCounts, preview.Targets.Length,
                        preview.NewDecisions, preview.Targets.Length - preview.NewDecisions, preview.Files.Length, preview.ExcludedChanges ) ) ),
                WrappedText( request.Filters ),
                WrappedText( UiText.ReviewBatchHelp ),
                WrappedText( UiText.Format( UiText.ReviewBatchDrafts, request.PendingDrafts ) )
            ],
            accept,
            files );
    }

    private static string FileCaption( ComparedFile? file ) => file is null ? UiText.ChangeUnknownResource :
        UiText.Format( UiText.ChangeFileCaption, file.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, file.Path );
}
