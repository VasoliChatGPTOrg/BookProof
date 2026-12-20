using System.Text.Json;

namespace Vipl.BookProof.CodeMetrics;

internal static class CommandMatrix
{
    internal const string Snapshot = "docs/design/workspaces-v17/command-matrix.md";

    internal static int Run( string[] args )
    {
        if ( args is not ( [ _ ] or [ _, "--check" ] ) )
        {
            Console.Error.WriteLine( "Expected command-matrix <Full catalog JSON> [--check]" );
            return 2;
        }
        var catalog = JsonElement.Parse( File.ReadAllBytes( args[ 0 ] ) );
        var root = Directory.GetCurrentDirectory();
        var rendered = Render( ReadCatalog( catalog ), new( root ), new( root ) );
        if ( args.Length == 1 )
        {
            File.WriteAllText( Snapshot, rendered );
            return 0;
        }
        if ( File.Exists( Snapshot ) && File.ReadAllText( Snapshot ).ReplaceLineEndings( "\n" ) == rendered )
            return 0;
        Console.Error.WriteLine( $"{Snapshot} is stale. Regenerate it from the current Full host." );
        return 1;
    }

    internal static Dictionary<string, string> ReadCatalog( JsonElement catalog )
    {
        var entries = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var item in catalog.EnumerateArray() )
        {
            var id = item.GetProperty( "Id" ).GetString();
            var category = item.GetProperty( "Category" ).GetString();
            if ( string.IsNullOrWhiteSpace( id ) || string.IsNullOrWhiteSpace( category ) || !entries.TryAdd( id, category ) )
            {
                throw new InvalidDataException( $"Invalid or repeated command '{id}'." );
            }
            if ( !item.GetProperty( "Registered" ).GetBoolean() )
            {
                throw new InvalidDataException( $"Full has no handler for '{id}'." );
            }
        }
        if ( entries.Count == 0 )
        {
            throw new InvalidDataException( "The Full catalog is empty." );
        }
        return entries;
    }

    private static string Files( IEnumerable<string> names ) => string.Join( "<br>", names.Select( name => $"`{name}`" ) );

    internal static string Render( Dictionary<string, string> commands, CommandSources sources, CommandEvidence evidence )
    {
        var rows = new List<string>();
        var unplaced = 0;
        foreach ( var ( id, category ) in commands )
        {
            var handlers = sources.Handlers( id ).ToArray();
            var tests = Files( evidence.Tests( id ) );
            var documents = string.Join( ", ", evidence.Documents( id ) );
            var placements = Files( sources.Placements( id ) );
            if ( handlers.Length != 1 || tests.Length == 0 || documents.Length == 0 )
            {
                throw new InvalidDataException( $"Expected one handler, tests and design coverage for '{id}'. Found [{Files( handlers )}], [{tests}], [{documents}]." );
            }
            if ( placements.Length == 0 )
            {
                placements = "—";
                unplaced ++;
            }
            rows.Add( $"| `{id}` | {category} | {Files( handlers )} | {placements} | {tests} | {documents} |" );
        }
        var header = $"""
            # Command matrix

            [#471](https://github.com/VasoliChatGPTOrg/BookProof/issues/471) tracks the commands in the Full desktop host.
            The host verifies registration after startup. Roslyn locates the handler source, placements and tests.
            Placement includes menus and workspaces beyond the initial Edit view.

            Run both commands from the repository root. Append `--check` to the second command to verify the snapshot.

            ```sh
            dotnet run --project tests/BookProof.App.Tests -c Release -- --command-catalog artifacts/commands.json
            dotnet run --project tools/BookProof.CodeMetrics -c Release -- command-matrix artifacts/commands.json
            ```

            ## Summary

            - Commands in the catalog: {commands.Count}
            - Router registration found for {rows.Count} commands
            - Placed in no ribbon, menu or workspace file: {unplaced}
            - Named by no test: 0
            - Described by no coverage document: 0

            ## Matrix

            | Command | Category | Handler | Placement | Tests | Coverage |
            | --- | --- | --- | --- | --- | --- |
            """;
        return header.ReplaceLineEndings( "\n" ) + "\n" + string.Join( '\n', rows ) + "\n";
    }
}
