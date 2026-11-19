using System.Diagnostics.CodeAnalysis;
using BookProof.Localization.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using RoslynText = Microsoft.CodeAnalysis.Text.SourceText;

internal sealed partial class CoreSuite
{
    private async Task Generators()
    {
        await Test( "Catalog accessors are generated in key order only for catalogs with namespace and access metadata",
            () =>
        {
            var output = GenerateCatalog( Catalog( "<data name='Zeta'><value>z</value></data><data name='Alpha'><value>a</value></data>" ) );
            Check( output.Contains( "namespace Sample.Localization;" ) && output.Contains( "internal static partial class Strings" ) );
            Check( output.IndexOf( "internal static string Alpha => Get();", StringComparison.Ordinal ) < output.IndexOf( "internal static string Zeta => Get();", StringComparison.Ordinal ) );
            Check( !output.Contains( "#error" ) && GenerateCatalog( Catalog( "<data name='Alpha'><value>a</value></data>" ), access: null ).Length == 0 );
            return Task.CompletedTask;
        } );
        await Test( "Catalog generation turns invalid, duplicate, reserved, non-string and malformed entries into compile errors",
            () =>
        {
            var output = GenerateCatalog( Catalog( "<data name='bad key'><value>x</value></data><data name='Get'><value>x</value></data><data name='Same'><value>1</value></data>"
                + "<data name='Same'><value>2</value></data><data name='Logo' type='System.Byte[], mscorlib'><value>AA==</value></data>" ) );
            Check( output.Contains( "#error Resource name 'bad key'" ) && output.Contains( "#error Resource name 'Get'" ) && output.Contains( "#error Resource name 'Same'" ) );
            Check( output.Contains( "#error Resource 'Logo' is not a string" ) && !output.Contains( "bad key =>" ) && !output.Contains( "string Get =>" ) );
            Check( GenerateCatalog( "<root><data name='Open'>" ).Contains( "#error Strings.resx is not valid XML" ) );
            return Task.CompletedTask;
        } );
    }

    private static string Catalog( string entries ) => "<root>" + entries + "</root>";

    /// <summary>Runs the accessor generator over one catalog named Strings.resx and returns every generated source.</summary>
    private static string GenerateCatalog( string catalog, string? access = "internal" )
    {
        var driver = CSharpGeneratorDriver.Create( [ new CatalogAccessorGenerator().AsSourceGenerator() ], [ new CatalogFile( "Strings.resx", catalog ) ], optionsProvider: new CatalogOptions( access ) );
        var result = driver.RunGenerators( CSharpCompilation.Create( "Catalogs" ) ).GetRunResult();
        return string.Concat( result.GeneratedTrees.Select( tree => tree.ToString() ) );
    }

    private sealed class CatalogFile( string path, string text ) : AdditionalText
    {
        public override string Path => path;

        public override RoslynText GetText( CancellationToken cancellationToken = default ) => RoslynText.From( text );
    }

    private sealed class CatalogOptions( string? access ) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options( new() );

        public override AnalyzerConfigOptions GetOptions( SyntaxTree tree ) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions( AdditionalText textFile ) => access is null ? GlobalOptions : new Options( new()
        {
            [ "build_metadata.AdditionalFiles.CatalogNamespace" ] = "Sample.Localization",
            [ "build_metadata.AdditionalFiles.CatalogAccess" ] = access
        } );
    }

    private sealed class Options( Dictionary<string, string> values ) : AnalyzerConfigOptions
    {
        public override bool TryGetValue( string key, [ NotNullWhen( true ) ] out string? value ) => values.TryGetValue( key, out value );
    }
}
