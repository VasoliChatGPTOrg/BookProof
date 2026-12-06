namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ReviewReportCommand = "review-report";

    private void RegisterReviewReportCommand() => _commandRouter.Register( ReviewReportCommand, ExportReviewReportAsync, ReviewReportUnavailable );

    private string? ReviewReportUnavailable() => FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish
        : LiveComparison is null || !_analysis.IsComparisonCurrent( Session.Project ) ? UiText.CompareBothBooksBeforeExportingTheReviewReport : null;

    /// <summary>
    /// Writes the current differences with their decisions, the restored identities and the recorded PDF evidence. The report is captured
    /// before the destination is chosen and refused when the comparison changed meanwhile, so it never mixes two comparisons.
    /// </summary>
    private async Task ExportReviewReportAsync()
    {
        if ( Refused( ReviewReportUnavailable() ) || LiveComparison is not { } comparison )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var report = ComparisonReviewReports.Create( comparison, session.Project, State.SkippedChanges, State.RestoredChanges );
        var path = await SaveLivePathAsync( FilePatterns.ReviewReportFileName, FilePatterns.ReviewReportPattern ).ConfigureAwait(false);
        if ( path is null )
            return;
        if ( !ReferenceEquals( session, Session ) || session.ChangeVersion != version || !ReferenceEquals( comparison, LiveComparison ) )
        {
            GlobalStatus.Text = UiText.ReviewReportComparisonChanged;
            return;
        }

        await WriteFileAsync( FileWrite.Report,
            async () =>
            {
                await Storage.WriteReviewReportAsync( report, path, ProtectedFileInputs() ).ConfigureAwait(false);
                GlobalStatus.Text = UiText.Format( UiText.ReviewReportExported, report.Rows.Length, report.Unresolved, report.Reviewed, report.Skipped, report.Restored );
            } ).ConfigureAwait(false);
    }
}
