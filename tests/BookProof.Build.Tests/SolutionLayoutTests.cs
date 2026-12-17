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
        Assert.All( projects, project => Assert.False( LinksSources( project ), project ) );
        foreach ( var project in new[]
        {
            "src/BookProof.SingleView/BookProof.SingleView.csproj", "tests/BookProof.SingleView.Tests/BookProof.SingleView.Tests.csproj"
        } )
        {
            Assert.DoesNotContain( project, projects );
            Assert.True( LinksSources( project ), project );
        }
    }

    private static bool LinksSources( string project ) =>
        XDocument.Load( Path.Combine( Repository.Root, project ) ).Descendants( "Compile" ).Attributes( "Include" )
            .Any( include => include.Value.StartsWith( "../", StringComparison.Ordinal ) || include.Value.StartsWith( "$(", StringComparison.Ordinal ) );
}
