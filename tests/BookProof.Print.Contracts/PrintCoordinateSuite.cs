using Vipl.BookProof.Core;
using Vipl.BookProof.References;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Print.Contracts;

public sealed class PrintCoordinateSuite : BookFixtureSuite
{
    // Issue #428, representative scenario 5: "Print a digitalized book with new pagination while retaining its original academic citation coordinates."
    // The same book goes to two paper sizes. The cited passage lands on different printed pages, and A51 leads to it in the book and in both prints.
    [ Fact( DisplayName = "A passage keeps its canonical coordinate in the book and in prints whose pages break elsewhere" ) ]
    public async Task CoordinatesSurvivePagination()
    {
        const string chapter = "chapter.xhtml", cited = "p40", passage = "Passage 40";
        var token = TestContext.Current.CancellationToken;
        var book = await ChapterBook( ( chapter, string.Concat( Enumerable.Range( 0, 60 ).Select( index => $"<p id='p{index}'>Passage {index} of the digitized edition.</p>" ) ) ) );
        var original = ResourceBytes( book );
        ReferenceScheme scheme = new( "kant-a", 1, "Kant A", "kant", [ new( "page", ReferenceLevelKind.Number, "A" ) ] );
        ReferenceSystemLibrary library = new()
        {
            Works = [ new( "kant", "Kritik der reinen Vernunft" ) ],
            Schemes = [ scheme ],
            Coordinates = [ new( Guid.NewGuid(), scheme.Id, new( [ "51" ] ), new( chapter, cited, passage ) ) ]
        };

        var small = await PrintedPageAsync( "A6" );
        var large = await PrintedPageAsync( "A4" );
        Assert.NotEqual( small, large );
        Assert.True( SameResources( book, original ), "Printing changed the book" );
        return;

        async Task<int> PrintedPageAsync( string paper )
        {
            var print = await BookPrintService.RenderAsync( BookSnapshot.Capture( book, ct: token ), PrintProfileStating( ( "paper", paper ) ), cancellationToken: token );
            var place = ReferenceNavigation.Search( book, library, "A51", scheme.Id, ct: token ).Single().Span!.Value.Start;
            Assert.StartsWith( passage, book.GetDocumentSource( place.Path )[ place.Offset .. ], StringComparison.Ordinal );
            var page = Assert.Single( print.Layout.Pages, page => page.TextRuns.Any( run => run.Source is { Path: var path, ElementId: cited } && path == place.Path ) );
            Assert.Contains( passage, string.Concat( page.TextRuns.Where( run => run.Source?.ElementId == cited ).Select( run => run.Text ) ), StringComparison.Ordinal );
            return page.Index;
        }
    }
}
