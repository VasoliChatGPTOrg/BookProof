using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.ReviewEngine.Tests;

internal sealed partial class ReviewEngineSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await CultureIndependenceChecks();

        await ValidationStateChecks();
        await SemanticAnalysis();
        await ReportChecks();
        // #598 and #656: preserve PreparationSuite.Automation's exact before/after comparison after moving it to ReviewEngine.
        await Test( "A changed source compares by its lines with both original and resulting numbers",
            () =>
        {
            var comparison = SourceComparison.CompareSource( "a.xhtml", "<p>One</p>\n<p>Two</p>\n<p>Three</p>", "<p>One</p>\n<p>2</p>\n<p>Three</p>\n<p>Four</p>" );
            Check( comparison.Lines.Where( line => line.Kind != SourceLineKind.Same ).Select( line => ( line.Kind, line.BeforeLine, line.AfterLine, line.Text ) )
                    .SequenceEqual( [ ( SourceLineKind.Removed, 2, null, "<p>Two</p>" ), ( SourceLineKind.Added, null, 2, "<p>2</p>" ), ( SourceLineKind.Added, null, 4, "<p>Four</p>" ) ] ),
                "The changed source did not compare by its lines" );
            return Task.CompletedTask;
        } );
        return Complete();
    }
}
