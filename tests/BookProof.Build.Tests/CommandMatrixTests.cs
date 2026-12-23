using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Vipl.BookProof.CodeMetrics;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class CommandMatrixTests
{
    // #471, #635, #638. Missing handlers, duplicated IDs and blank categories must never produce a green matrix.
    [ Theory ]
    [ InlineData( "[]" ) ]
    [ InlineData( """[{"Id":"sample","Category":"Group","Registered":false}]""" ) ]
    [ InlineData( """[{"Id":"sample","Category":"","Registered":true}]""" ) ]
    [ InlineData( """[{"Id":"sample","Category":"Group","Registered":true},{"Id":"sample","Category":"Group","Registered":true}]""" ) ]
    public void IncompleteExportsAreRejected( string json ) =>
        Assert.Throws<InvalidDataException>( () => CommandMatrix.ReadCatalog( JsonElement.Parse( json ) ) );

    // #471 and #647. Compare every handler and placement, including module surfaces, against reviewed evidence.
    [ Fact ]
    public void EverySourceAndPlacementMatchesTheMatrix()
    {
        var sources = new CommandSources( Repository.Root );
        foreach ( var line in File.ReadLines( Path.Combine( Repository.Root, CommandMatrix.Snapshot ) ).Where( line => line.StartsWith( "| `", StringComparison.Ordinal ) ) )
        {
            var columns = line.Split( '|' ).Select( value => value.Trim() ).ToArray();
            var id = columns[ 1 ].Trim( '`' );
            Assert.False( string.IsNullOrWhiteSpace( columns[ 2 ] ) );
            var handler = Assert.Single( sources.Handlers( id ) );
            Assert.Equal( columns[ 3 ].Trim( '`' ), handler );
            var placements = columns[ 4 ].Split( "<br>" ).Where( value => value != "—" ).Select( value => value.Trim( '`' ) );
            Assert.Equal( placements, sources.Placements( id ) );
            // #647. Regenerating the matrix must not silently drop dynamically registered workspace choices.
            if ( handler == "WorkspaceRegistry.cs" )
            {
                Assert.Contains( "WorkspaceLayoutPicker.cs", sources.Placements( id ) );
            }
        }
    }

    // #675, #704. The menu's command ID belongs to the first item of each row, not the group or caption.
    [ Fact ]
    public void MenuSectionsIdentifyOnlyCommandRows()
    {
        var menu = SyntaxFactory.ParseCompilationUnit( """
            Section( "save", 10, () => Labels.Project,
                ( Files.Open, 10, () => Labels.Open ),
                ( Files.Save, 20, () => Labels.Save ) );
            Other( Groups.View, 20, () => Labels.View, ( Files.Hidden, 30, () => Labels.Hidden ) );
            """ );
        Assert.Equal( [ "Files.Open", "Files.Save" ], CommandSources.MenuCommands( menu ).Select( command => command.ToString() ) );
    }

    private static readonly Lazy<CommandEvidence> Evidence = new( () => new( Repository.Root ) );

    private static string[] CatalogIds() => [ .. File.ReadLines( Path.Combine( Repository.Root, CommandMatrix.Snapshot ) )
        .Where( line => line.StartsWith( "| `", StringComparison.Ordinal ) )
        .Select( line => line.Split( '`' )[ 1 ] ) ];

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
