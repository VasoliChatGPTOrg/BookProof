using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

internal static class Repository
{
    internal static readonly string Root = typeof( Repository ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single( item => item.Key == "RepositoryRoot" ).Value!;

    private static readonly string[] Trees = [ "src", "tests", "tools" ];

    internal static IEnumerable<string> Files( string pattern ) =>
        Trees.SelectMany( tree => Directory.EnumerateFiles( Path.Combine( Root, tree ), pattern, SearchOption.AllDirectories ) )
            .Where( path => !Path.GetRelativePath( Root, path ).Split( Path.DirectorySeparatorChar ).Any( part => part is "bin" or "obj" ) );

    // #643. Each policy owns the lifetime of the registry it inspects.
    internal static JsonDocument OpenModuleRegistry() =>
        JsonDocument.Parse( File.ReadAllBytes( Path.Combine( Root, "build", "modules.json" ) ) );

    internal static string Source( string project, string file ) => Path.Combine( Root, "src", "BookProof." + project, file );

    internal static CompilationUnitSyntax Parse( string project, string file ) =>
        SyntaxFactory.ParseCompilationUnit( File.ReadAllText( Source( project, file ) ) );

    internal static async Task<string> RunAsync( string directory, int expected, string command, params string[] arguments )
    {
        var start = new ProcessStartInfo( command )
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach ( var argument in arguments )
        {
            start.ArgumentList.Add( argument );
        }
        using var process = Process.Start( start )!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync( TestContext.Current.CancellationToken );
        Assert.True( expected == process.ExitCode, await error + await output );
        return await output;
    }

    internal static async Task<JsonElement> ItemsAsync( string project, string kinds, params string[] properties )
    {
        var output = await RunAsync( Root, 0, "dotnet",
            [ "msbuild", "src/BookProof." + project, "-nologo", "-getItem:" + kinds, .. properties ] );
        using var document = JsonDocument.Parse( output );
        return document.RootElement.GetProperty( "Items" ).Clone();
    }
}
