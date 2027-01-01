using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

// #650 and #667. Preserve the original CoreSuite.ReviewReportChecks cases and assertions with their owner.
public sealed partial class ReviewSuite
{
    // #713 and #325. A project can travel between operating systems before its review is exported.
    [ Theory ]
    [ InlineData( @"C:\Users\private\scan.pdf" ) ]
    [ InlineData( @"\\server\private\scan.pdf" ) ]
    [ InlineData( "/home/private/scan.pdf" ) ]
    [ InlineData( @"archive/private\scan.pdf" ) ]
    [ InlineData( "scan.pdf" ) ]
    public async Task ExportsOnlyThePdfFileName( string path )
    {
        var ( _, _, comparison ) = await ComparedChapters( "<p>one</p>", "<p>two</p>" );
        ReviewProject project = new()
        {
            PdfName = path
        };
        var report = ComparisonReviewReports.Create( comparison, project, [], [] );
        Assert.Equal( "scan.pdf", report.Pdf );
        Assert.Equal( path, project.PdfName );
    }

    // Issue #325 (review-report): the comparison review report lists stable IDs, each review status, excerpts, PDF
    // evidence and file names only.
    [ Fact( DisplayName = "Comparison review report lists stable IDs with unresolved, reviewed, skipped and restored status, excerpts, PDF evidence and file names only" ) ]
    public async Task ReportsStableIds()
    {
        var ( before, after, comparison ) = await ComparedChapters( "<p>alpha one beta two gamma three delta</p>", "<p>alpha uno beta dos gamma tres delta</p>" );
        var ( reviewed, skipped, open ) = ( comparison.Changes[ 0 ], comparison.Changes[ 1 ], comparison.Changes[ 2 ] );
        var project = new ReviewProject
        {
            Before = before,
            After = after,
            PdfName = "scan.pdf",
            Reviewed = [ reviewed.Fingerprint ],
            PdfVerifications = [ new( reviewed.Fingerprint, "hash", 4, reviewed.BeforeStart, reviewed.BeforeLength, reviewed.AfterStart, reviewed.AfterLength, "chapter.xhtml", "chapter.xhtml", "map", null, DateTimeOffset.UnixEpoch ) ]
        };
        var report = ComparisonReviewReports.Create( comparison, project, [ skipped.Fingerprint, reviewed.Fingerprint ], [ "gone", open.Fingerprint ] );
        Assert.True( report.Rows.Select( row => ( row.Id, row.Status ) ).SequenceEqual( [ ( reviewed.Fingerprint, ChangeReviewStatus.Reviewed ), ( skipped.Fingerprint, ChangeReviewStatus.Skipped ), ( open.Fingerprint, ChangeReviewStatus.Unresolved ), ( "gone", ChangeReviewStatus.Restored ) ] )
            && ( report.Unresolved, report.Reviewed, report.Skipped, report.Restored ) == ( 1, 1, 1, 1 ),
            "The report did not keep each identity's decision" );
        var first = report.Rows[ 0 ];
        Assert.True( first is { Before: "one", After: "uno", File: "chapter.xhtml", Pdf.Page: 4, Pdf.HasRegion: false }
            && first.Context!.Contains( "alpha one beta" )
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
        await ComparisonReviewReports.WriteAsync( located, destination, [], ct: TestContext.Current.CancellationToken );
        var json = await File.ReadAllTextAsync( destination, cancellationToken: TestContext.Current.CancellationToken );
        using var document = JsonDocument.Parse( json );
        Assert.True( document.RootElement.GetProperty( "format" ).GetString() == ComparisonReviewReports.FormatName
            && document.RootElement.GetProperty( "rows" )[ 1 ].GetProperty( "status" ).GetString() == "unresolved",
            "The report did not identify its format or statuses" );
        Assert.True( !json.Contains( "private" )
            && document.RootElement.GetProperty( "pdf" ).GetString() == "scan.pdf", "The report disclosed a source folder" );
        var refused = false;
        try
        {
            await ComparisonReviewReports.WriteAsync( report, Path.Combine( folder, "review.txt" ), [], ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            refused = true;
        }

        Assert.True( refused && !File.Exists( Path.Combine( folder, "review.txt" ) ), "A non-JSON report destination was accepted" );
        Directory.Delete( folder, true );
    }

    // Issue #499 (TD-52): the report is written through a generated JSON contract instead of reflection. It must keep the
    // exact text the reflection serializer wrote (member order, camel-case names and enum values, nulls, escaping and
    // indentation), so every scope, granularity and status is compared with the reflection output it replaced.
    [ Fact( DisplayName = "Generated comparison review report JSON matches the reflection serializer for every scope, granularity and status" ) ]
    public void MatchesReportJson()
    {
        var reflection = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { ReflectionReference.EnumNames( JsonNamingPolicy.CamelCase ) }
        };
        var recorded = DateTimeOffset.Parse( "2026-11-16T01:00:00+01:00", CultureInfo.InvariantCulture );
        ImmutableArray<ComparisonReviewRow> rows = [ new( "a1", 1, ChangeReviewStatus.Reviewed, "Changed", "text/čitanje.xhtml", "one <b>&</b>", "uno \"quoted\"", "alpha one beta", new( 4, true, recorded ) ),
            new( "b2", 2, ChangeReviewStatus.Skipped, "Inserted", "chapter.xhtml", null, "dos", "beta two", new( 5, false, recorded ) ),
            new( "c3", 3, ChangeReviewStatus.Unresolved, "Deleted", "chapter.xhtml", "three", null, "gamma three", null ),
            new( "gone", null, ChangeReviewStatus.Restored, null, null, null, null, null, null ) ];
        foreach ( var scope in Enum.GetValues<TextScope>() )
        {
            foreach ( var granularity in Enum.GetValues<DiffGranularity>() )
            {
                var report = new ComparisonReviewReport( ComparisonReviewReports.FormatName, ComparisonReviewReports.CurrentVersion, "original.html", null, "scan.pdf", scope, granularity, 1, 1, 1, 1, rows );
                Assert.True( ComparisonReviewReports.Serialize( report ) == ReflectionReference.Serialize( report, reflection ), $"The generated report JSON differs from the reflection output for {scope} and {granularity}" );
            }
        }
    }
}
