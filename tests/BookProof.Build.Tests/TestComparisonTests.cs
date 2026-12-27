using System.Xml.Linq;
using Vipl.BookProof.CodeMetrics;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class TestComparisonTests
{
    // #703. GUI shard 3 in Checks 2732 reported ten skipped rows but notExecuted=0.
    // Reordering is harmless. Equal totals must not conceal a different skipped case or duplicate.
    [ Fact ]
    public void ComparisonPreservesSkippedCasesAndMultiplicity()
    {
        var baseline = Report( 2, "first", "second", "first" );
        Assert.Empty( baseline.Differences( Report( 2, "second", "first", "first" ) ) );
        Assert.NotEmpty( baseline.Differences( Report( 2, "first", "first", "second" ) ) );
        Assert.NotEmpty( baseline.Differences( Report( 2, "second", "second", "first" ) ) );
    }

    // #703. Even identical empty or truncated TRX files cannot establish warm build parity.
    [ Fact ]
    public void EmptyAndTruncatedReportsAreRejected()
    {
        Assert.Throws<InvalidDataException>( () => Report( 0 ) );
        Assert.Throws<InvalidDataException>( () => Report( 2, "first" ) );
    }

    private static TestComparison Report( int passed, params string[] names )
    {
        XNamespace trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
        var results = names.Select( ( name, index ) => new XElement( trx + "UnitTestResult",
            new XAttribute( "testName", name ), new XAttribute( "testId", "255784a5-4541-e41c-e91a-215a9d08fb30" ),
            new XAttribute( "outcome", index < passed ? "Passed" : "NotExecuted" ) ) );
        return new( new XElement( trx + "TestRun",
            new XElement( trx + "Results", results ),
            new XElement( trx + "ResultSummary",
                new XAttribute( "outcome", "Completed" ),
                new XElement( trx + "Counters", new XAttribute( "total", names.Length ),
                    new XAttribute( "passed", passed ), new XAttribute( "failed", 0 ) ) ) ) );
    }
}
