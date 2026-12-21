using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class ModuleGraphTests
{
    // #665, #675. A fixture or an imported target can add a runtime dependency without editing the owner project.
    [ Fact ]
    public async Task PackageAndContractInputsMatchTheEvaluatedRestoreGraph()
    {
        using var registry = Repository.OpenModuleRegistry();
        var modules = registry.RootElement.GetProperty( "modules" ).EnumerateArray().ToArray();
        var owners = modules.Concat( registry.RootElement.GetProperty( "contracts" ).EnumerateArray() ).ToArray();
        var ids = modules.ToDictionary( Project, Id );
        using var graph = await RestoreGraphAsync( owners.SelectMany( Projects ) );
        var projects = graph.RootElement.GetProperty( "projects" );

        foreach ( var owner in owners )
        {
            var declared = owner.TryGetProperty( "dependencies", out var dependencies )
                ? dependencies.EnumerateArray().Select( item => item.GetString()! ).ToHashSet()
                : [];
            // The analyzer is a compiler input with ReferenceOutputAssembly=false, outside NuGet's runtime graph.
            declared.Remove( "BookProof.Module.Generators" );
            var evaluated = Projects( owner ).SelectMany( References ).ToHashSet();
            evaluated.Remove( Id( owner ) );
            Assert.True( declared.SetEquals( evaluated ),
                $"{Id( owner )} missing [{string.Join( ", ", evaluated.Except( declared ) )}], extra [{string.Join( ", ", declared.Except( evaluated ) )}]" );
        }

        return;

        // Follow fixtures and external projects only as far as the next package boundary.
        IEnumerable<string> References( string project )
        {
            var frameworks = projects.GetProperty( project ).GetProperty( "restore" ).GetProperty( "frameworks" );
            return frameworks.EnumerateObject()
                .SelectMany( framework => framework.Value.GetProperty( "projectReferences" ).EnumerateObject() )
                .SelectMany( reference => ids.TryGetValue( reference.Name, out var id ) ? [ id ] : References( reference.Name ) );
        }
    }

    private static string Id( JsonElement entry ) => entry.GetProperty( "id" ).GetString()!;

    private static string Project( JsonElement entry ) =>
        Path.GetFullPath( entry.GetProperty( "project" ).GetString()!, Repository.Root );

    private static IEnumerable<string> Projects( JsonElement owner )
    {
        yield return Project( owner );
        if ( !owner.TryGetProperty( "tests", out var tests ) )
        {
            yield break;
        }
        foreach ( var test in tests.EnumerateArray() )
        {
            yield return Project( test );
        }
    }

    private static async Task<JsonDocument> RestoreGraphAsync( IEnumerable<string> projects )
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var solution = Path.Combine( folder.FullName, "Modules.slnx" );
            var graph = Path.Combine( folder.FullName, "graph.json" );
            new XElement( "Solution", projects.Distinct().Select( path => new XElement( "Project", new XAttribute( "Path", path ) ) ) ).Save( solution );
            // #665. Keep this one-shot graph evaluation in process so reusable workers cannot hold the redirected output open.
            await Repository.RunAsync( Repository.Root, 0, "dotnet", "msbuild", solution, "-nologo",
                "-t:GenerateRestoreGraphFile", $"-p:RestoreGraphOutputPath={graph}", "-p:Configuration=Release", "-m:1", "-nr:false" );
            return JsonDocument.Parse( await File.ReadAllBytesAsync( graph ) );
        }
        finally
        {
            folder.Delete( true );
        }
    }
}
