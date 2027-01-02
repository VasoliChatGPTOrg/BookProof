namespace Vipl.BookProof.Review;

/// <summary>Both export choices refer to the same comparison and the same decisions.</summary>
public sealed record ReviewReportPreview( ComparisonReviewReport All, ComparisonReviewReport Visible, bool HasDrafts );

/// <summary>Inspect the scope and the excluded rows before choosing a destination.</summary>
public sealed class ReviewReportDialog : DialogView
{
    public ReviewReportDialog( ReviewReportPreview preview )
    {
        Title = ReviewText.RibbonComparisonReviewReport;
        Classes.Add( StudioClasses.ReviewBatchDialog );
        var all = preview.All;
        var visible = Forms.Register( "ReviewReportVisibleOnly", new CheckBox
        {
            IsChecked = false,
            Content = WrappedText( ReviewText.ReviewBatchVisibleQueue )
        }, ReviewText.ReviewBatchVisibleQueue );
        var counts = Forms.Register( "ReviewReportCounts", WrappedText( string.Empty ) );
        var rows = Forms.Register( "ReviewReportRows", new ListBox(), Title );
        var save = Forms.Register( "ReviewReportContinue", Forms.PrimaryButton( ControlsText.Save, () => visible.IsChecked == true ) );
        visible.IsCheckedChanged += ( _, _ ) => Refresh();
        Refresh();
        var scope = ControlsText.Format( ControlsText.TwoPartDetail, ChangeTypeText.Scope( all.Scope ),
            all.Granularity == DiffGranularity.Character ? ReviewText.DiffGranularityCharacters : ReviewText.DiffGranularityWords );
        Content = Forms.PreviewForm( [ DialogTitle( Title ), WrappedText( scope ),
            WrappedText( preview.HasDrafts ? ReviewText.ComparisonDraftsPendingHelp : string.Empty ), visible, counts ], save, rows );
        return;

        void Refresh()
        {
            var selected = visible.IsChecked == true ? preview.Visible : all;
            var included = selected.Rows.Select( row => row.Number ).ToHashSet();
            save.IsEnabled = selected.Rows.Length > 0;
            counts.Text = ControlsText.Format( ControlsText.VisibleChangeCount, selected.Rows.Length, all.Rows.Length, string.Empty );
            rows.ItemsSource = all.Rows.Select( row =>
            {
                var status = row.Status switch
                {
                    ChangeReviewStatus.Reviewed => ReviewText.ChangeReviewedState,
                    ChangeReviewStatus.Skipped => ReviewText.ChangeSkippedState,
                    ChangeReviewStatus.Restored => ReviewText.RestoredChangesFilter,
                    _ => ReviewText.ChangePendingState
                };
                var detail = ControlsText.Format( ControlsText.TwoPartDetail, status, row.File ?? row.Id );
                if ( row.Number is { } number )
                {
                    detail = ControlsText.Format( ControlsText.TwoPartDetail, number, detail );
                }
                return included.Contains( row.Number ) ? detail : ControlsText.Format( ControlsText.TwoPartDetail, ReviewText.Excluded, detail );
            } ).ToArray();
        }
    }
}
