using Vipl.BookProof.CodeMetrics;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class CommandMatrixTests
{
    private static readonly Lazy<CommandEvidence> Evidence = new( () => new( Repository.Root ) );

    private static string[] CatalogIds() => File.ReadLines( Path.Combine( Repository.Root, "docs/design/workspaces-v17/command-matrix.md" ) )
        .Where( line => line.StartsWith( "| `", StringComparison.Ordinal ) )
        .Select( line => line.Split( '`' )[ 1 ] )
        .ToArray();

    // #471. The desktop host checks the exact row sequence against its composed catalog during startup tests.
    [ Fact ]
    public void CommandRowsAreUnique()
    {
        var ids = CatalogIds();
        Assert.NotEmpty( ids );
        Assert.Distinct( ids );
        Assert.All( ids, id => Assert.Matches( "^[a-z0-9-]+$", id ) );
    }

    // #604. The untested and undocumented budgets reached zero. A new command must satisfy both.
    [ Fact ]
    public void EveryCommandHasTestAndDesignEvidence()
    {
        var evidence = Evidence.Value;
        Assert.All( CatalogIds(), id => Assert.NotEmpty( evidence.Tests( id ) ) );
        Assert.All( CatalogIds(), id => Assert.NotEmpty( evidence.Documents( id ) ) );
    }

    // #471. A comment or a matching icon in another command's positional pattern is not test evidence.
    [ Fact ]
    public void OnlyCommandIdsCountInDefinitionPatterns()
    {
        const string source = """
            // Execute( "commented" );
            var found = FileCommands.Definitions is [ ( "open", "label", "folder" ) ];
            Execute( "save-as" );
            """;
        Assert.Equal( [ "open", "save-as" ], CommandEvidence.TestIds( source ) );
    }
}
