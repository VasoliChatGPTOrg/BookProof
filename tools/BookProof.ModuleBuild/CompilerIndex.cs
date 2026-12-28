using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Vipl.BookProof.ModuleBuild;

internal sealed partial class PackageStore
{
    internal void Index( Module module, string revision )
    {
        var directory = Path.Combine( root, ".bookproof", "impact" );
        var project = Path.GetDirectoryName( Path.Combine( root, module.Project ) )!;
        var verified = Upstream( module, false );
        var references = plan.Modules.Where( item => verified.ContainsKey( item.Id ) )
            .Select( item => Receipt( Path.Combine( root, ".bookproof", "module-upstream", item.FileName ) ).Reference )
            .OfType<ReferenceProof>().ToDictionary( proof => proof.Assembly, StringComparer.Ordinal );
        var parts = new Dictionary<string, string>( StringComparer.Ordinal );
        var index = CompilerIndex.Read( project, directory, references, revision, verified.ContainsKey( "BookProof.Module.Generators" ), parts );
        Console.WriteLine( JsonSerializer.Serialize( parts, BuildJson.Default.PackageHashes ) );
        File.WriteAllBytes( Path.Combine( directory, "index.json" ), JsonSerializer.SerializeToUtf8Bytes( index, BuildJson.Default.SymbolIndex ) );
    }
}

// #703. Replay only the front end, with inputs captured from the real MSBuild invocation. No restore or emit.
internal static class CompilerIndex
{
    // #703. Both the compiler inputs and the generated source bytes enter the context hash.
    // Only the SDK regex generator can accompany the exact set of local catalog accessors.
    internal static bool CatalogOutputs( string project, string generated, IEnumerable<string> inputs, string[] outputs, IEnumerable<string> analyzers )
    {
        const string generator = "Vipl.BookProof.Generators.Localization.CatalogAccessorGenerator";
        var expected = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var input in inputs )
        {
            var path = Path.GetFullPath( input, project );
            if ( Path.GetDirectoryName( path ) != Path.Combine( project, "Localization" )
                || Path.GetExtension( path ) != ".resx" )
                return false;

            expected.Add( Path.Combine( generated, "BookProof.Generators", generator, Path.GetFileNameWithoutExtension( path ) + ".g.cs" ) );
        }
        if ( expected.Count == 0 )
        {
            return false;
        }
        if ( outputs.Length != expected.Count + 1 )
        {
            return expected.SetEquals( outputs );
        }

        const string assembly = "System.Text.RegularExpressions.Generator";
        var pack = Path.GetFullPath( Path.Combine( RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "packs",
            "Microsoft.NETCore.App.Ref", Environment.Version.ToString(), "analyzers", "dotnet", "cs" ) );
        var providers = analyzers.Where( file => Path.GetFileName( file ) == assembly + ".dll" );
        if ( !providers.SequenceEqual( [ Path.Combine( pack, assembly + ".dll" ) ] ) )
        {
            return false;
        }
        expected.Add( Path.Combine( generated, assembly, assembly + ".RegexGenerator", "RegexGenerator.g.cs" ) );
        return expected.SetEquals( outputs );
    }

    internal static SymbolIndex Read( string project, string directory, IReadOnlyDictionary<string, ReferenceProof> references, string revision,
        bool hasCatalogGenerator = false, Dictionary<string, string>? parts = null )
    {
        var lines = File.ReadAllLines( Path.Combine( directory, "compiler.rsp" ) );
        var arguments = CSharpCommandLineParser.Default.Parse( lines, project, null );
        if ( arguments.Errors.Any( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error )
            || arguments.SourceFiles.IsEmpty || arguments.MetadataReferences.IsEmpty )
        {
            throw new InvalidDataException( "Incomplete compiler inputs" );
        }

        var context = new StringBuilder().Append( typeof( CSharpCompilation ).Assembly.ManifestModule.ModuleVersionId );
        var start = 0;
        var fallback = new List<string>();
        foreach ( var line in lines )
        {
            // NuGet locations contain the resolved package versions. Hash the actual references and aliases below.
            if ( !line.StartsWith( "/reference:", StringComparison.OrdinalIgnoreCase ) )
            {
                context.Append( '\0' ).Append( line );
            }
        }
        FinishPart( "options" );
        foreach ( var file in arguments.AnalyzerConfigPaths.Concat( arguments.AnalyzerReferences.Select( analyzer => analyzer.FilePath ) )
            .Concat( arguments.AdditionalFiles.Select( additional => additional.Path ) ) )
        {
            var path = Path.GetFullPath( file, project );
            context.Append( '\0' ).Append( path ).Append( '\0' ).Append( PackageVerifier.Hash( path ) );
        }
        FinishPart( "analyzers" );
        var generated = Path.Combine( directory, "generated" );
        var files = Directory.Exists( generated ) ? Directory.GetFiles( generated, "*.cs", SearchOption.AllDirectories ) : [];
        var catalogs = hasCatalogGenerator && CatalogOutputs( project, generated, arguments.AdditionalFiles.Select( file => file.Path ), files,
            arguments.AnalyzerReferences.Select( analyzer => analyzer.FilePath ) );
        if ( arguments.AdditionalFiles.Length > 0 && !catalogs || Directory.EnumerateFiles( project, "*.axaml", SearchOption.AllDirectories ).Any()
            || Directory.EnumerateFiles( project, "*.xaml", SearchOption.AllDirectories ).Any() )
        {
            fallback.Add( "additional files or XAML" );
        }

        var metadata = arguments.MetadataReferences.Select( reference =>
            MetadataReference.CreateFromFile( Path.GetFullPath( reference.Reference, project ), reference.Properties ) ).ToArray();
        var sourceContext = new StringBuilder();
        var sources = arguments.SourceFiles.Select( file => file.Path ).ToList();
        if ( files.Length > 0 && !catalogs )
        {
            fallback.Add( "source generators" );
        }
        sources.AddRange( files.Order( StringComparer.Ordinal ) );
        var trees = new List<SyntaxTree>();
        var generatedDirectory = Path.Combine( project, "obj", "Debug", "net11.0" );
        foreach ( var file in sources )
        {
            var path = Path.GetFullPath( file, project );
            var tree = CSharpSyntaxTree.ParseText( File.ReadAllText( path ), arguments.ParseOptions, path );
            trees.Add( tree );
            var assemblyInfo = Path.GetDirectoryName( path ) == generatedDirectory && path.EndsWith( ".AssemblyInfo.cs", StringComparison.Ordinal );
            sourceContext.Append( '\0' ).Append( path ).Append( '\0' ).Append( assemblyInfo
                ? InspectionMetadata.Source( tree, revision ) : PackageVerifier.Hash( path ) );
        }
        var compilation = CSharpCompilation.Create( arguments.CompilationName, trees, metadata, arguments.CompilationOptions );
        var diagnostics = compilation.GetDiagnostics();
        if ( diagnostics.Any( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error ) )
        {
            throw new InvalidDataException( "Could not reproduce the compiler model" );
        }
        // #703, run 2704. Bind every reference before deciding whether its contract affected this consumer.
        // Keep exact inputs for unknown binaries and require a clean model on both sides of an unused hit.
        var used = fallback.Count == 0 && !diagnostics.Any( diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning )
            ? compilation.GetUsedAssemblyReferences().ToHashSet() : null;
        foreach ( var reference in metadata )
        {
            var path = reference.FilePath!;
            var file = Path.GetFileName( path );
            var hash = PackageVerifier.Hash( path );
            context.Append( '\0' ).Append( file ).Append( '\0' ).Append( reference.Properties.Kind )
                .Append( reference.Properties.EmbedInteropTypes ).AppendJoin( ',', reference.Properties.Aliases ).Append( '\0' );
            if ( !references.TryGetValue( file, out var proof ) || proof.Implementation != hash
                || proof.Contract.Length != 64 || !proof.Contract.All( char.IsAsciiHexDigitLower ) )
            {
                context.Append( "exact:" ).Append( hash );
            }
            else if ( used is not null && !used.Contains( reference ) && compilation.GetAssemblyOrModuleSymbol( reference ) is IAssemblySymbol assembly )
            {
                context.Append( "unused:" ).Append( assembly.Identity );
            }
            else
            {
                context.Append( "ref:" ).Append( proof.Contract );
            }
        }
        FinishPart( "references" );
        context.Append( sourceContext );
        FinishPart( "sources" );
        return SymbolIndex.Create( compilation, SymbolIndex.Hash( context.ToString() ), fallback );

        // #703. Explain a miss without changing the bytes or the order of the compiler context.
        void FinishPart( string name )
        {
            if ( parts is null )
                return;

            parts[ name ] = SymbolIndex.Hash( context.ToString( start, context.Length - start ) );
            start = context.Length;
        }
    }
}
