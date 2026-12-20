using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    // #491, #653, #659 and #667. SingleView stays outside the solution and each edition reports its own test results.
    [ Fact ]
    public void LinuxBuildsAndTestsEverySingleViewEdition()
    {
        const string project = "tests/BookProof.SingleView.Tests";
        var steps = Steps( Jobs[ "linux-checks" ] ).ToArray();
        Assert.Contains( steps, step => Field( step, "run" )?.StartsWith( $"dotnet build {project} -c Release", StringComparison.Ordinal ) == true );
        var editions = steps.Where( step => Field( step, "uses" ) == "./.github/actions/integration-tests"
                && Field( step[ "with" ], "project" ) == Path.GetFileName( project ) )
            .Select( step => Field( step[ "with" ], "omit" ) ?? string.Empty );
        Assert.Equal( [ string.Empty, "Lexicon", "Publishing", "References", "Zotero" ], editions.Order( StringComparer.Ordinal ) );
    }
}
