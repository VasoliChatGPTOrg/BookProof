using System.Text.Json;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    // #741. A preview is mandatory before picking a destination. Only an explicit choice limits the export to the current filter.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Comparison review report exports reviewed, skipped and unresolved identities, refuses a changed comparison and keeps the books" ) ]
    public void ComparisonReviewReportExportsReviewed()
    {
        var ( studio, list, first ) = OpenFirstOfTwoChanges();
        Execute( studio, "reviewed" );
        var second = list.Items.OfType<TextChange>().Single( change => change.Fingerprint != first.Fingerprint );
        SelectChange( list, second );
        Execute( studio, "skip-change" );
        var ( original, revision ) = SnapshotBooks( studio );
        var path = Path.Combine( TempDirectory, "comparison-review.json" );
        string? pattern = null;
        studio.Files.SavePath = ( _, offered ) =>
        {
            pattern = offered;
            return Task.FromResult<string?>( null );
        };
        var ( preview, operation ) = OpenViewDialog<ReviewReportDialog>( studio, "review-report" );
        InvokeTextDialogButton( preview, ControlsText.Cancel, operation );
        Assert.Null( pattern );
        Assert.False( File.Exists( path ) );

        ContinueReport();
        Assert.True( pattern == "*.json" && !File.Exists( path ), "Cancelling the destination wrote a report" );

        studio.Files.SavePath = ( _, _ ) =>
        {
            studio.Session.MarkReviewed( second, true );
            return Task.FromResult<string?>( path );
        };
        ContinueReport();
        Assert.True( !File.Exists( path ) && studio.GlobalStatus.Text == ReviewText.ReviewReportComparisonChanged, "A report captured before the comparison changed was written" );
        studio.Session.MarkReviewed( second, false );

        SelectReviewFilter( studio, 2 );
        Assert.Equal( 1, ListedChangeCount( studio ) );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        ContinueReport();
        using var report = JsonDocument.Parse( File.ReadAllText( path ) );
        var statuses = report.RootElement.GetProperty( "rows" ).EnumerateArray()
            .ToDictionary( row => row.GetProperty( "id" ).GetString()!, row => row.GetProperty( "status" ).GetString() );
        Assert.True( report.RootElement.GetProperty( "format" ).GetString() == ComparisonReviewReports.FormatName
            && statuses[ first.Fingerprint ] == "reviewed" && statuses[ second.Fingerprint ] == "skipped" && BooksPreserved( studio, original, revision )
            && studio.GlobalStatus.Text == UiText.Format( ReviewText.ReviewReportExported, 2, 0, 1, 1, 0 ),
            "The exported report lost a decision: " + studio.GlobalStatus.Text );
        var visiblePath = Path.Combine( TempDirectory, "visible-review.json" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( visiblePath );
        ContinueReport( visibleOnly: true );
        using var visible = JsonDocument.Parse( File.ReadAllText( visiblePath ) );
        var visibleRow = Assert.Single( visible.RootElement.GetProperty( "rows" ).EnumerateArray() );
        Assert.Equal( first.Fingerprint, visibleRow.GetProperty( "id" ).GetString() );
        Assert.True( BooksPreserved( studio, original, revision ) );
        studio.CloseTestSession();

        var single = OpenNavigationRevision();
        Assert.True( single.SearchCommandsFor( "review-report" ).Single( match => match.Id == "review-report" ).DisabledReason == ReviewText.CompareBothBooksBeforeExportingTheReviewReport,
            "The review report was offered without a comparison" );
        return;

        void ContinueReport( bool visibleOnly = false )
        {
            var ( dialog, exporting ) = OpenViewDialog<ReviewReportDialog>( studio, "review-report" );
            var filter = Find<CheckBox>( dialog, "ReviewReportVisibleOnly" );
            Assert.False( filter.IsChecked );
            if ( visibleOnly )
            {
                filter.IsChecked = true;
                SaveCapture( dialog, "win19-741-filtered-report-preview.png" );
            }
            ClickNamed( dialog, "ReviewReportContinue" );
            Pump( exporting );
            Pump( studio.WhenIdleAsync() );
        }
    }
}
