using System.Text.Json;

namespace Vipl.BookProof.CodeMetrics;

// #471 (9 December) and #671. The module registry says which editions install the package that handles a command.
internal sealed class CommandEditions
{
    private const string Reading = "Reading";
    private readonly Dictionary<string, string> _modules;
    private readonly ( string Platform, HashSet<string> Modules )[] _exclusions;
    private readonly HashSet<string> _reading;

    internal CommandEditions( string root )
    {
        var registry = JsonElement.Parse( File.ReadAllBytes( Path.Combine( root, "build/modules.json" ) ) );
        _modules = registry.GetProperty( "modules" )
            .EnumerateArray()
            .ToDictionary( module => Path.GetFileNameWithoutExtension( Text( module.GetProperty( "project" ) ) ), module => Text( module.GetProperty( "id" ) ) );
        _exclusions = [ .. registry.GetProperty( "platform_exclusions" )
            .EnumerateObject()
            .Select( platform => ( platform.Name, Names( platform.Value ) ) ) ];
        _reading = Names( registry.GetProperty( "contracts" )
            .EnumerateArray()
            .Single( contract => Text( contract.GetProperty( "id" ) ) == "reading-edition" )
            .GetProperty( "dependencies" ) );
    }

    /// <summary>Full with the platforms that leave the package out, and Reading where the reader installs it. The desktop host is part of Full only.</summary>
    internal string Of( string project )
    {
        if ( !_modules.TryGetValue( project, out var module ) )
            return "Full";
        var absent = _exclusions.Where( platform => platform.Modules.Contains( module ) ).Select( platform => platform.Platform ).ToArray();
        var full = absent.Length == 0 ? "Full" : $"Full without {string.Join( ", ", absent )}";
        return _reading.Contains( module ) ? $"{full}; {Reading}" : full;
    }

    private static string Text( JsonElement value ) => value.GetString() ?? throw new InvalidDataException( "The module registry has an entry without a name." );

    private static HashSet<string> Names( JsonElement values ) => [ .. values.EnumerateArray().Select( Text ) ];
}
