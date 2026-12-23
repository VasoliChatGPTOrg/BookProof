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
    [ InlineData( """[{"Id":"sample","Category":"Group","Registered":false,"WorksWith":[]}]""" ) ]
    [ InlineData( """[{"Id":"sample","Category":"","Registered":true,"WorksWith":[]}]""" ) ]
    [ InlineData( """[{"Id":"sample","Category":"Group","Registered":true,"WorksWith":[]},{"Id":"sample","Category":"Group","Registered":true,"WorksWith":[]}]""" ) ]
    public void IncompleteExportsAreRejected( string json ) =>
        Assert.Throws<InvalidDataException>( () => CommandMatrix.ReadCatalog( JsonElement.Parse( json ) ) );

    // #471 and #647. Compare every handler and placement, including module surfaces, against reviewed evidence.
    [ Fact ]
    public void EverySourceAndPlacementMatchesTheMatrix()
    {
        var sources = new CommandSources( Repository.Root );
        foreach ( var columns in Rows() )
        {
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

    // #471 (9 December) and #671. A command that moves to another package, or a package that leaves an edition, makes the matrix stale.
    [ Fact ]
    public void EveryCommandNamesItsOwnerStatesAndEditions()
    {
        var sources = new CommandSources( Repository.Root );
        var editions = new CommandEditions( Repository.Root );
        foreach ( var columns in Rows() )
        {
            var owner = sources.Project( Assert.Single( sources.Handlers( columns[ 1 ].Trim( '`' ) ) ) );
            Assert.Equal( owner, columns[ 7 ] );
            Assert.Matches( "^(more|(none|design|code|pdf)(, (design|code|pdf))*)$", columns[ 8 ] );
            Assert.Equal( editions.Of( owner ), columns[ 9 ] );
        }
    }

    // #471 and #671. The host belongs to Full, a shared package also to Reading, and the print engine to no phone.
    [ Theory ]
    [ InlineData( "BookProof.App", "Full" ) ]
    [ InlineData( "BookProof.Reading", "Full; Reading" ) ]
    [ InlineData( "BookProof.Print", "Full without Android, iOS" ) ]
    [ InlineData( "BookProof.Zotero.Desktop", "Full without Browser, Android, iOS" ) ]
    public void EditionsFollowTheRegistry( string project, string expected ) => Assert.Equal( expected, new CommandEditions( Repository.Root ).Of( project ) );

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

    private static IEnumerable<string[]> Rows() => File.ReadLines( Path.Combine( Repository.Root, CommandMatrix.Snapshot ) )
        .Where( line => line.StartsWith( "| `", StringComparison.Ordinal ) )
        .Select( line => line.Split( '|', StringSplitOptions.TrimEntries ) );

    private static string[] CatalogIds() => [ .. Rows().Select( columns => columns[ 1 ].Trim( '`' ) ) ];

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
