using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite : BookFixtureSuite
{
    static ReviewEngineSuite() => ReviewEdits.Register();

    // #598 and #656: preserve PreparationSuite.Automation's exact before/after comparison after moving it to ReviewEngine.
    [ Fact( DisplayName = "A changed source compares by its lines with both original and resulting numbers" ) ]
    public void ComparesChangedLines()
    {
        var comparison = SourceComparison.CompareSource( "a.xhtml", "<p>One</p>\n<p>Two</p>\n<p>Three</p>", "<p>One</p>\n<p>2</p>\n<p>Three</p>\n<p>Four</p>", ct: TestContext.Current.CancellationToken );
        Assert.True( comparison.Lines.Where( line => line.Kind != SourceLineKind.Same ).Select( line => ( line.Kind, line.BeforeLine, line.AfterLine, line.Text ) ).SequenceEqual( [ ( SourceLineKind.Removed, 2, null, "<p>Two</p>" ), ( SourceLineKind.Added, null, 2, "<p>2</p>" ), ( SourceLineKind.Added, null, 4, "<p>Four</p>" ) ] ),
            "The changed source did not compare by its lines" );
    }

    // #667. Rebuild after each edit so no projection survives a revision change.
    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
}
