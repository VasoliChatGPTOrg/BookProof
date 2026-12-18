using System.Text.Json;
using System.Xml.Linq;

namespace Vipl.BookProof.Architecture.Tests;

/// <summary>Checks declared edges, including conditional references that may be inactive on the runner.</summary>
internal sealed class ModuleGraph
{
    private readonly string _root;
    private readonly Dictionary<string, string> _projects;
    private readonly Dictionary<string, JsonElement> _owners;

    internal ModuleGraph( string root, JsonElement registry )
    {
        _root = Path.GetFullPath( root );
        var modules = registry.GetProperty( "modules" ).EnumerateArray().ToArray();
        _projects = modules.ToDictionary( entry => Required( entry, "id" ), entry => Resolve( _root, Required( entry, "project" ) ) );
        _owners = modules.Concat( Items( registry, "contracts" ) ).ToDictionary( entry => Required( entry, "id" ) );
    }

    internal IEnumerable<string> Owners => _owners.Keys;

    private static string Required( JsonElement entry, string key ) =>
        entry.GetProperty( key ).GetString() ?? throw new InvalidDataException( key );

    private static IEnumerable<JsonElement> Items( JsonElement entry, string key ) =>
        entry.TryGetProperty( key, out var values ) ? values.EnumerateArray() : [];

    private static string Resolve( string directory, string path ) =>
        Path.GetFullPath( path.Replace( "$(MSBuildThisFileDirectory)", "" ).Replace( '\\', '/' ), directory );

    private string Relative( string path )
    {
        var relative = Path.GetRelativePath( _root, path ).Replace( '\\', '/' );
        if ( Path.IsPathRooted( relative ) || relative == ".." || relative.StartsWith( "../", StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( $"Reference outside the repository: {path}" );
        }
        return relative;
    }

    internal void Verify( string owner )
    {
        var entry = _owners[ owner ];
        var inputs = Items( entry, "inputs" ).Select( value => value.GetString() ).ToHashSet();
        var expected = Items( entry, "dependencies" ).Select( value => value.GetString()! ).ToHashSet();
        var actual = new HashSet<string>();
        var visited = new HashSet<string>();
        Inspect( Resolve( _root, Required( entry, "project" ) ) );
        if ( _projects.ContainsKey( owner ) && actual.Contains( owner ) )
        {
            throw new InvalidDataException( $"{owner} references itself in production" );
        }
        foreach ( var test in Items( entry, "tests" ) )
        {
            Inspect( Resolve( _root, Required( test, "project" ) ) );
        }
        if ( _projects.ContainsKey( owner ) && !actual.Remove( owner ) )
        {
            throw new InvalidDataException( $"{owner} tests must reference the package under test" );
        }
        if ( !actual.SetEquals( expected ) )
        {
            throw new InvalidDataException( $"{owner} missing dependencies [{string.Join( ", ", actual.Except( expected ) )}], unused dependencies [{string.Join( ", ", expected.Except( actual ) )}]" );
        }

        return;

        void Inspect( string file )
        {
            if ( !visited.Add( file ) )
                return;
            var directory = Path.GetDirectoryName( file )!;
            var document = XElement.Load( file );
            foreach ( var element in document.DescendantsAndSelf() )
            {
                CheckFoundation( owner, element );
                var include = ( string? ) element.Attribute( "Include" );
                switch ( element.Name.LocalName )
                {
                    case "None" or "Content" when include?.Contains( "samples/", StringComparison.Ordinal ) == true:
                        foreach ( var sample in include.Split( ';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ) )
                        {
                            var samplePath = Relative( Resolve( directory, sample ) );
                            if ( samplePath.StartsWith( "samples/", StringComparison.Ordinal ) && !inputs.Contains( "samples" ) && !inputs.Contains( samplePath ) )
                            {
                                throw new InvalidDataException( $"{file} untracked sample {samplePath}" );
                            }
                        }
                        break;
                    case "BookProofModuleReference" when !string.IsNullOrEmpty( include ):
                        var path = ( string? ) element.Attribute( "ProjectPath" );
                        if ( path is null || !_projects.TryGetValue( include, out var project ) || Resolve( directory, path ) != project )
                        {
                            throw new InvalidDataException( $"{file} source and package targets differ for {include}" );
                        }
                        actual.Add( include );
                        break;
                    case "ProjectReference" when !string.IsNullOrEmpty( include ):
                        var target = Resolve( directory, include );
                        var relative = Relative( target );
                        if ( relative.StartsWith( "external/", StringComparison.Ordinal ) )
                            break;
                        if ( relative.StartsWith( "src/", StringComparison.Ordinal ) || _projects.ContainsValue( target ) )
                        {
                            throw new InvalidDataException( $"{file} bypasses the package graph with {relative}" );
                        }
                        var input = Relative( Path.GetDirectoryName( target )! );
                        if ( !inputs.Contains( input ) )
                        {
                            throw new InvalidDataException( $"{file} untracked fixture input {input}" );
                        }
                        Inspect( target );
                        break;
                    case "Import" when ( string? ) element.Attribute( "Project" ) is { } import:
                        var imported = Resolve( directory, import );
                        var name = Relative( imported );
                        if ( name.StartsWith( "build/editions/", StringComparison.Ordinal ) )
                        {
                            Inspect( imported );
                        }
                        if ( name.StartsWith( "build/test-host/", StringComparison.Ordinal ) && !inputs.Contains( "build/test-host" ) )
                        {
                            throw new InvalidDataException( $"{file} missing test host input" );
                        }
                        break;
                }
            }
        }
    }

    internal static void CheckFoundation( string owner, XElement item )
    {
        if ( owner is not ( "BookProof.Module.Core" or "BookProof.Module.Composition" ) )
            return;
        var name = ( string? ) item.Attribute( "Include" );
        if ( item.Name.LocalName == "PackageReference" && name?.StartsWith( "BookProof.Module.", StringComparison.OrdinalIgnoreCase ) == true )
        {
            throw new InvalidDataException( $"{owner} bypasses the package graph with {name}" );
        }
        if ( item.Name.LocalName != "BookProofModuleReference" || name == owner )
            return;
        if ( name == "BookProof.Module.Generators" && ( string? ) item.Attribute( "OutputItemType" ) == "Analyzer"
            && ( string? ) item.Attribute( "ReferenceOutputAssembly" ) == "false" )
            return;
        throw new InvalidDataException( $"{owner} cannot depend on {name}. Register contributions in the feature module." );
    }
}
