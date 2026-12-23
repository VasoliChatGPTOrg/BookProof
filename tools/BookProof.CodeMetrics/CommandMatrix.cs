using System.Text.Json;

namespace Vipl.BookProof.CodeMetrics;

/// <summary>A command of the running Full host with the document states in which it is offered.</summary>
internal sealed record CatalogCommand( string Category, string WorksWith );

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
        var rendered = Render( ReadCatalog( catalog ), new( root ), new( root ), new( root ) );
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

    internal static Dictionary<string, CatalogCommand> ReadCatalog( JsonElement catalog )
    {
        var entries = new Dictionary<string, CatalogCommand>( StringComparer.Ordinal );
        foreach ( var item in catalog.EnumerateArray() )
        {
            var id = item.GetProperty( "Id" ).GetString();
            var category = item.GetProperty( "Category" ).GetString();
            if ( string.IsNullOrWhiteSpace( id ) || string.IsNullOrWhiteSpace( category ) || !entries.TryAdd( id, new( category, ReadStates( item ) ) ) )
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

    private static string ReadStates( JsonElement item )
    {
        var states = item.GetProperty( "WorksWith" ).EnumerateArray().Select( state => state.GetString() ).ToArray();
        return states.Length == 0 ? "more" : string.Join( ", ", states );
    }

    private static string Files( IEnumerable<string> names ) => string.Join( "<br>", names.Select( name => $"`{name}`" ) );

    internal static string Render( Dictionary<string, CatalogCommand> commands, CommandSources sources, CommandEvidence evidence, CommandEditions editions )
    {
        var rows = new List<string>();
        var unplaced = 0;
        foreach ( var ( id, command ) in commands )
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
            var owner = sources.Project( handlers[ 0 ] );
            rows.Add( $"| `{id}` | {command.Category} | {Files( handlers )} | {placements} | {tests} | {documents} | {owner} | {command.WorksWith} | {editions.Of( owner )} |" );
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

            Owner is the project that holds the handler. Editions names where that project is installed ([editions](../EDITION-MATRIX-671.md));
            Reading registers only the commands of its own three tabs. Works with lists the states in which Full offers the command:
            `none` is an empty project, `design` and `code` are an EPUB revision with a marked word, `pdf` is a scan in focus beside both books.
            `more` stands for a command that needs something else, such as a table, a chosen finding or a citation at the caret.

            | Command | Category | Handler | Placement | Tests | Coverage | Owner | Works with | Editions |
            | --- | --- | --- | --- | --- | --- | --- | --- | --- |
            """;
        return header.ReplaceLineEndings( "\n" ) + "\n" + string.Join( '\n', rows ) + "\n";
    }
}
