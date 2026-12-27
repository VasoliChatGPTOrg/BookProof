using System.Xml.Linq;

namespace Vipl.BookProof.CodeMetrics;

internal sealed class TestComparison
{
    private static readonly XNamespace Trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
    private readonly Dictionary<Result, int> counts = [];

    private sealed record Result( Guid Id, string Name, string Outcome );

    internal static int Run( string[] args )
    {
        if ( args.Length < 3 )
        {
            Console.Error.WriteLine( "Expected compare-trx <full> <incremental> <artifact> [artifact ...]" );
            return 1;
        }
        foreach ( var artifact in args.Skip( 2 ) )
        {
            var baseline = Read( args[ 0 ], artifact );
            var current = Read( args[ 1 ], artifact );
            var changes = baseline.Differences( current ).ToArray();
            if ( changes.Length != 0 )
            {
                Console.Error.WriteLine( $"{artifact} differs: {string.Join( Environment.NewLine, changes )}" );
                return 1;
            }
            Console.WriteLine( $"{artifact}: {baseline.counts.Values.Sum()} matching test results." );
        }
        return 0;
    }

    private static TestComparison Read( string root, string artifact )
    {
        var path = Directory.EnumerateFiles( Path.Combine( root, artifact ), "*.trx" ).Single();
        return new( XElement.Load( path ) );
    }

    internal TestComparison( XElement run )
    {
        var summary = run.Element( Trx + "ResultSummary" );
        if ( run.Name != Trx + "TestRun" || ( string? ) summary?.Attribute( "outcome" ) != "Completed" )
        {
            throw new InvalidDataException( "Expected a completed test run." );
        }
        var passed = 0;
        foreach ( var row in run.Element( Trx + "Results" )?.Elements() ?? [] )
        {
            var name = ( string? ) row.Attribute( "testName" );
            var outcome = ( string? ) row.Attribute( "outcome" );
            if ( row.Name != Trx + "UnitTestResult" || string.IsNullOrWhiteSpace( name ) ||
                 !Guid.TryParse( ( string? ) row.Attribute( "testId" ), out var id ) || id == Guid.Empty ||
                 outcome is not ( "Passed" or "NotExecuted" ) )
            {
                throw new InvalidDataException( $"Unexpected test result for {name}: {outcome}." );
            }
            var result = new Result( id, name, outcome );
            counts[ result ] = counts.GetValueOrDefault( result ) + 1;
            if ( outcome == "Passed" )
            {
                passed ++;
            }
        }
        // #703. VSTest can report notExecuted=0 for skipped rows. Check the actual outcomes above.
        var counters = summary.Element( Trx + "Counters" );
        if ( passed == 0 || ( int? ) counters?.Attribute( "passed" ) != passed ||
             ( int? ) counters?.Attribute( "total" ) != counts.Values.Sum() || ( int? ) counters?.Attribute( "failed" ) != 0 )
        {
            throw new InvalidDataException( "Missing or inconsistent test results." );
        }
    }

    internal IEnumerable<string> Differences( TestComparison current )
    {
        foreach ( var row in counts.Keys.Union( current.counts.Keys ) )
        {
            var before = counts.GetValueOrDefault( row );
            var after = current.counts.GetValueOrDefault( row );
            if ( before != after )
            {
                yield return $"{row.Name} ({row.Id}, {row.Outcome}): {before} -> {after}";
            }
        }
    }
}
