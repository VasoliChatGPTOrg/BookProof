using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// #670. The former test_code_tools cases exercise the actual CLI and its Git baseline reader.
public sealed partial class MetricsTests : IDisposable
{
    private static readonly string Tool = typeof( MetricsTests ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single( item => item.Key == "MetricsTool" ).Value!;
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory( "bookproof-metrics-" );

    public void Dispose() => _root.Delete( true );

    private string Write( string source, string name = "src/Sample.cs" )
    {
        var path = Path.Combine( _root.FullName, name );
        Directory.CreateDirectory( Path.GetDirectoryName( path )! );
        File.WriteAllText( path, source );
        return path;
    }

    private async Task<string> Run( int expected, string command, params string[] arguments )
    {
        var start = new ProcessStartInfo( command )
        {
            WorkingDirectory = _root.FullName,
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

    private async Task Baseline()
    {
        await Run( 0, "git", "init", "-q" );
        await Run( 0, "git", "add", "." );
        await Run( 0, "git", "-c", "user.name=Metrics", "-c", "user.email=test@example.invalid", "commit", "-qm", "Fixture" );
    }

    private async Task<JsonElement> Report()
    {
        var json = await Run( 0, "dotnet", Tool, "report", "--baseline", "HEAD", "--line-limit", "12" );
        return JsonElement.Parse( json );
    }

    private async Task<( JsonElement Before, JsonElement After )> Application()
    {
        var group = ( await Report() ).GetProperty( "application" );
        return ( group.GetProperty( "before" ), group.GetProperty( "after" ) );
    }

    private static long Number( JsonElement data, string field = "syntax_tokens" ) => data.GetProperty( field ).GetInt64();

    // TD-13. Names and literal length affect bytes but leave syntax size unchanged.
    [ Fact ]
    public async Task RenamingKeepsSyntaxSize()
    {
        Write( "class Sample { int Read(int x) => x + 1; }" );
        await Baseline();
        Write( "class Sample { int Read(int sourcePosition) => sourcePosition + 1; } // Explanation" );
        var ( before, after ) = await Application();
        Assert.Equal( Number( before ), Number( after ) );
        Assert.True( Number( before, "bytes" ) < Number( after, "bytes" ) );
    }

    // TD-13. Removing lines cannot earn a syntax reduction.
    [ Fact ]
    public async Task CompressionRaisesDensity()
    {
        Write( "class Sample\n{\n    int Read(int x) => x + 1;\n}\n" );
        await Baseline();
        Write( "class Sample{int Read(int x)=>x+1;}" );
        var ( before, after ) = await Application();
        Assert.Equal( Number( before ), Number( after ) );
        Assert.True( Number( after, "code_lines" ) < Number( before, "code_lines" ) );
        Assert.True( Number( after, "lines_above_limit" ) > Number( before, "lines_above_limit" ) );
    }

    // TD-13. Names and values are single syntax units in AXAML.
    [ Fact ]
    public async Task CountsMarkup()
    {
        const string name = "src/Sample.axaml";
        Write( """<Panel><Text Text="Short" /></Panel>""", name );
        await Baseline();
        Write( """<DocumentWorkspace><Caption Caption="Descriptive text" /></DocumentWorkspace>""", name );
        var ( before, after ) = await Application();
        Assert.Equal( Number( before ), Number( after ) );
        Assert.Equal( 0, Number( after, "csharp_tokens" ) );
        Assert.Equal( Number( after ), Number( after, "markup_tokens" ) );
    }

    // TD-13. Asset and intermediate files must never affect the comparison.
    [ Fact ]
    public async Task IgnoresBuildProducts()
    {
        Write( "class Sample { }" );
        await Baseline();
        foreach ( var folder in new[] { "Assets", "bin", "obj" } )
        {
            Write( "class Extra { int Value; }", $"src/{folder}/Ignored.cs" );
        }
        var ( before, after ) = await Application();
        Assert.Equal( Number( before ), Number( after ) );
        Assert.Equal( 1, Number( after, "syntax_files" ) );
    }

    // TD-13. Moving constants into configuration still contributes to application size.
    [ Fact ]
    public async Task CountsResourcesAndConfiguration()
    {
        Write( """class Sample { string Caption = "Readable label"; }""" );
        await Baseline();
        Write( """<root><data name="Caption"><value>Readable label</value></data></root>""", "src/UiText.resx" );
        Write( """{"Delay": 180, "Mode": "Default"}""", "src/appsettings.json" );
        var ( before, after ) = await Application();
        Assert.True( Number( after ) > Number( before ) );
        Assert.True( Number( after, "resource_tokens" ) > 0 );
        Assert.Equal( 9, Number( after, "configuration_tokens" ) );
        Assert.Equal( 3, Number( after, "syntax_files" ) );
    }

    // #670. Preserve Unicode scalar counts and baseline bytes across multiple Git blobs.
    [ Fact ]
    public async Task SeparatesTextAndSyntax()
    {
        Write( "К\n\n📘 ", "docs/Two words.md" );
        Write( "echo 1", "tests/sample.ps1" );
        await Baseline();
        Write( "К\n", "docs/Two words.md" );
        var report = await Report();
        var docs = report.GetProperty( "documentation" );
        var before = docs.GetProperty( "before" );
        Assert.Equal( 9, Number( before, "bytes" ) );
        Assert.Equal( 2, Number( before, "nonblank_lines" ) );
        Assert.Equal( 2, Number( before, "nonwhitespace_characters" ) );
        Assert.Equal( 66.67, docs.GetProperty( "byte_reduction_percent" ).GetDouble() );
        Assert.Equal( 1, Number( report.GetProperty( "tests" ).GetProperty( "before" ), "files" ) );
        Assert.Equal( JsonValueKind.Null, report.GetProperty( "tests" ).GetProperty( "token_reduction_percent" ).ValueKind );
    }
}
