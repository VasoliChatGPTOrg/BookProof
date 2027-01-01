using System.IO.Compression;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class SolutionLayoutTests
{
    // #710. Downloaded instructions must match the repository even when the checkout uses CRLF.
    [ Fact ]
    public void CodingSkillDownloadsMatchTheirSources()
    {
        var guide = File.ReadAllText( Path.Combine( Repository.Root, "docs", "CODING-SKILLS.md" ) );
        var skills = new DirectoryInfo( Path.Combine( Repository.Root, ".agents", "skills" ) ).GetDirectories();
        Assert.NotEmpty( skills );
        foreach ( var skill in skills )
        {
            var archive = $"downloads/coding-skills/{skill.Name}.zip";
            Assert.Contains( $"({archive}?raw=true)", guide );
            using var package = ZipFile.OpenRead( Path.Combine( Repository.Root, "docs", archive ) );
            var entry = Assert.Single( package.Entries, item => item.Name.Length > 0 );
            Assert.Equal( $"{skill.Name}/SKILL.md", entry.FullName );
            using var reader = new StreamReader( entry.Open() );
            Assert.Equal( File.ReadAllText( Path.Combine( skill.FullName, "SKILL.md" ) ), reader.ReadToEnd(), ignoreLineEndingDifferences: true );
        }
    }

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
                Assert.Equal( "../BookProof.StyleEngine.Tests/StyleFixtureSuite.cs", link );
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
