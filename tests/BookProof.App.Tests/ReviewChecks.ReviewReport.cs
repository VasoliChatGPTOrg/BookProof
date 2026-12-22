using System.Text.Json;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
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
        Execute( studio, "review-report" );
        Assert.True( pattern == "*.json" && !File.Exists( path ), "Cancelling the destination wrote a report" );

        studio.Files.SavePath = ( _, _ ) =>
        {
            studio.Session.MarkReviewed( second, true );
            return Task.FromResult<string?>( path );
        };
        Execute( studio, "review-report" );
        Assert.True( !File.Exists( path ) && studio.GlobalStatus.Text == ReviewText.ReviewReportComparisonChanged, "A report captured before the comparison changed was written" );
        studio.Session.MarkReviewed( second, false );

        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        Execute( studio, "review-report" );
        using var report = JsonDocument.Parse( File.ReadAllText( path ) );
        var statuses = report.RootElement.GetProperty( "rows" ).EnumerateArray()
            .ToDictionary( row => row.GetProperty( "id" ).GetString()!, row => row.GetProperty( "status" ).GetString() );
        Assert.True( report.RootElement.GetProperty( "format" ).GetString() == ComparisonReviewReports.FormatName
            && statuses[ first.Fingerprint ] == "reviewed" && statuses[ second.Fingerprint ] == "skipped" && BooksPreserved( studio, original, revision )
            && studio.GlobalStatus.Text == UiText.Format( ReviewText.ReviewReportExported, 2, 0, 1, 1, 0 ),
            "The exported report lost a decision: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();

        var single = OpenNavigationRevision();
        Assert.True( single.SearchCommandsFor( "review-report" ).Single( match => match.Id == "review-report" ).DisabledReason == ReviewText.CompareBothBooksBeforeExportingTheReviewReport,
            "The review report was offered without a comparison" );
    }
}
