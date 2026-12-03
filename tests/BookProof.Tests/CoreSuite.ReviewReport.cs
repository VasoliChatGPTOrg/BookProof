using System.Text.Json;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ReviewReportChecks()
    {
        await Test( "Comparison review report lists stable IDs with unresolved, reviewed, skipped and restored status, excerpts, PDF evidence and file names only",
            async () =>
        {
            var ( before, after, comparison ) = await ComparedChapters( "<p>alpha one beta two gamma three delta</p>", "<p>alpha uno beta dos gamma tres delta</p>" );
            var ( reviewed, skipped, open ) = ( comparison.Changes[ 0 ], comparison.Changes[ 1 ], comparison.Changes[ 2 ] );
            var project = new ReviewProject
            {
                Before = before,
                After = after,
                PdfName = "scan.pdf",
                Reviewed = [ reviewed.Fingerprint ],
                PdfVerifications = [ new( reviewed.Fingerprint, "hash", 4, reviewed.BeforeStart, reviewed.BeforeLength, reviewed.AfterStart, reviewed.AfterLength,
                    "chapter.xhtml", "chapter.xhtml", "map", null, DateTimeOffset.UnixEpoch ) ]
            };
            var report = ComparisonReviewReports.Create( comparison, project, [ skipped.Fingerprint, reviewed.Fingerprint ], [ "gone", open.Fingerprint ] );
            Check( report.Rows.Select( row => ( row.Id, row.Status ) ).SequenceEqual( [ ( reviewed.Fingerprint, ChangeReviewStatus.Reviewed ), ( skipped.Fingerprint, ChangeReviewStatus.Skipped ),
                ( open.Fingerprint, ChangeReviewStatus.Unresolved ), ( "gone", ChangeReviewStatus.Restored ) ] )
                && ( report.Unresolved, report.Reviewed, report.Skipped, report.Restored ) == ( 1, 1, 1, 1 ),
                "The report did not keep each identity's decision" );
            var first = report.Rows[ 0 ];
            Check( first is { Before: "one", After: "uno", File: "chapter.xhtml", Pdf.Page: 4, Pdf.HasRegion: false } && first.Context!.Contains( "alpha one beta" )
                && report.Rows[ 3 ] is { Before: null, Number: null },
                "Rows lost their excerpts, file or PDF evidence" );

            var folder = Directory.CreateTempSubdirectory( "bookproof-review-report" ).FullName;
            var destination = Path.Combine( folder, "review.json" );
            var located = ComparisonReviewReports.Create( comparison, new ReviewProject
            {
                Before = before,
                After = after,
                PdfName = Path.Combine( folder, "private", "scan.pdf" )
            }, [], [] );
            await ComparisonReviewReports.WriteAsync( located, destination, [] );
            var json = File.ReadAllText( destination );
            using var document = JsonDocument.Parse( json );
            Check( document.RootElement.GetProperty( "format" ).GetString() == ComparisonReviewReports.FormatName
                && document.RootElement.GetProperty( "rows" )[ 1 ].GetProperty( "status" ).GetString() == "unresolved",
                "The report did not identify its format or statuses" );
            Check( !json.Contains( "private" ) && document.RootElement.GetProperty( "pdf" ).GetString() == "scan.pdf", "The report disclosed a source folder" );
            var refused = false;
            try
            {
                await ComparisonReviewReports.WriteAsync( report, Path.Combine( folder, "review.txt" ), [] );
            }
            catch ( InvalidDataException )
            {
                refused = true;
            }

            Check( refused && !File.Exists( Path.Combine( folder, "review.txt" ) ), "A non-JSON report destination was accepted" );
            Directory.Delete( folder, true );
        } );
    }
}
