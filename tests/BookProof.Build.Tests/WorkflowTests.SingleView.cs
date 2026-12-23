using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class WorkflowTests
{
    // #675, #686. Desktop-only label callbacks once escaped the optional References guards.
    [ Fact ]
    public void DesktopBuildsWithoutReferencesInIsolation()
    {
        var steps = Steps( Jobs[ "linux-checks" ] );
        var step = Assert.Single( steps, item => Field( item, "id" ) == "desktop-without-references" );
        var command = Field( step, "run" );
        Assert.Contains( "dotnet build src/BookProof.App -c Release", command );
        Assert.Contains( "-p:BookProofIncludeReferences=false", command );
        Assert.Contains( "--artifacts-path", command );
        Assert.Contains( "BookProof.deps.json", command );
        Assert.Null( Field( step, "continue-on-error" ) );
    }

    // #491, #653, #658, #659 and #667. SingleView stays outside the solution and each edition reports its own test results.
    [ Fact ]
    public void LinuxBuildsAndTestsEverySingleViewEdition()
    {
        const string project = "tests/BookProof.SingleView.Tests";
        var steps = Steps( Jobs[ "linux-checks" ] ).ToArray();
        Assert.Contains( steps, step => Field( step, "run" )?.StartsWith( $"dotnet build {project} -c Release", StringComparison.Ordinal ) == true );
        var editions = steps.Where( step => Field( step, "uses" ) == "./.github/actions/integration-tests"
                && Field( step[ "with" ], "project" ) == Path.GetFileName( project ) )
            .Select( step => Field( step[ "with" ], "omit" ) ?? string.Empty );
        Assert.Equal( [ string.Empty, "Lexicon", "PrintWorkspace", "Publishing", "References", "Zotero" ], editions.Order( StringComparer.Ordinal ) );
    }
}
