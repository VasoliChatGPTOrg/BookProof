using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class SolutionLayoutTests
{
    // #491 and #519. Inspect each source once and restore the linked SingleView hosts separately for dependency review.
    [ Fact ]
    public void OnlyStandaloneSingleViewProjectsLinkDesktopSources()
    {
        var solution = XDocument.Load( Path.Combine( Repository.Root, "BookProof.slnx" ) );
        var projects = solution.Descendants( "Project" ).Select( node => ( string ) node.Attribute( "Path" )! ).ToArray();
        Assert.NotEmpty( projects );
        // #643. Isolated suites may share test fixtures only when they invalidate the consuming package.
        using var registry = Repository.OpenModuleRegistry();
        var modules = registry.RootElement.GetProperty( "modules" ).EnumerateArray()
            .Concat( registry.RootElement.GetProperty( "contracts" ).EnumerateArray() ).ToArray();
        foreach ( var project in projects )
        {
            foreach ( var link in LinkedSources( project ) )
            {
                Assert.StartsWith( "tests/", project );
                Assert.Contains( link, new[]
                {
                    "../BookProof.TestFixtures/DocumentFixtures.cs",
                    "../BookProof.TestFixtures/PortableBookFixtures.cs",
                    "../BookProof.ReviewEngine.Tests/ComparisonFixtures.cs",
                    "../BookProof.SourceEditing.Tests/DesignSelectionHost.cs",
                    "../BookProof.StyleEngine.Tests/StyleFixtureSuite.cs"
                } );
                var owner = Assert.Single( modules,
                    module => module.TryGetProperty( "tests", out var tests )
                    ? tests.EnumerateArray().Any( test => test.GetProperty( "project" ).GetString() == project )
                    : module.GetProperty( "project" ).GetString() == project );
                Assert.Contains( "tests/" + link[ 3 .. ], owner.GetProperty( "inputs" ).EnumerateArray().Select( input => input.GetString() ) );
            }
        }
        foreach ( var project in new[]
        {
            "src/BookProof.SingleView/BookProof.SingleView.csproj", "tests/BookProof.SingleView.Tests/BookProof.SingleView.Tests.csproj"
        } )
        {
            Assert.DoesNotContain( project, projects );
            Assert.NotEmpty( LinkedSources( project ) );
        }
    }

    private static IEnumerable<string> LinkedSources( string project ) =>
        XDocument.Load( Path.Combine( Repository.Root, project ) ).Descendants( "Compile" ).Attributes( "Include" )
            .Where( include => include.Value.StartsWith( "../", StringComparison.Ordinal ) || include.Value.StartsWith( "$(", StringComparison.Ordinal ) )
            .Select( include => include.Value );
}
