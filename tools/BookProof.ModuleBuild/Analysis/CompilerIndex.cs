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
        var index = CompilerIndex.Read( project, directory, references, revision );
        File.WriteAllBytes( Path.Combine( directory, "index.json" ), JsonSerializer.SerializeToUtf8Bytes( index, BuildJson.Default.SymbolIndex ) );
    }
}

// #703. Replay only the front end, with inputs captured from the real MSBuild invocation. No restore or emit.
internal static class CompilerIndex
{
    internal static SymbolIndex Read( string project, string directory, IReadOnlyDictionary<string, ReferenceProof> references, string revision )
    {
        var lines = File.ReadAllLines( Path.Combine( directory, "compiler.rsp" ) );
        var arguments = CSharpCommandLineParser.Default.Parse( lines, project, null );
        if ( arguments.Errors.Any( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error )
            || arguments.SourceFiles.IsEmpty || arguments.MetadataReferences.IsEmpty )
        {
            throw new InvalidDataException( "Incomplete compiler inputs" );
        }

        var context = new StringBuilder().Append( typeof( CSharpCompilation ).Assembly.ManifestModule.ModuleVersionId );
        var fallback = new List<string>();
        foreach ( var line in lines )
        {
            // NuGet locations contain the resolved package versions. Hash the actual references and aliases below.
            if ( !line.StartsWith( "/reference:", StringComparison.OrdinalIgnoreCase ) )
            {
                context.Append( '\0' ).Append( line );
            }
        }
        foreach ( var file in arguments.AnalyzerConfigPaths.Concat( arguments.AnalyzerReferences.Select( analyzer => analyzer.FilePath ) )
            .Concat( arguments.AdditionalFiles.Select( additional => additional.Path ) ) )
        {
            var path = Path.GetFullPath( file, project );
            context.Append( '\0' ).Append( path ).Append( '\0' ).Append( PackageVerifier.Hash( path ) );
        }
        if ( arguments.AdditionalFiles.Length > 0 || Directory.EnumerateFiles( project, "*.axaml", SearchOption.AllDirectories ).Any()
            || Directory.EnumerateFiles( project, "*.xaml", SearchOption.AllDirectories ).Any() )
        {
            fallback.Add( "additional files or XAML" );
        }

        var metadata = new List<MetadataReference>();
        foreach ( var reference in arguments.MetadataReferences )
        {
            var path = Path.GetFullPath( reference.Reference, project );
            var file = Path.GetFileName( path );
            var hash = PackageVerifier.Hash( path );
            context.Append( '\0' ).Append( file ).Append( '\0' ).Append( reference.Properties.Kind )
                .Append( reference.Properties.EmbedInteropTypes ).AppendJoin( ',', reference.Properties.Aliases ).Append( '\0' );
            if ( references.TryGetValue( file, out var proof ) && proof.Implementation == hash
                && proof.Contract.Length == 64 && proof.Contract.All( char.IsAsciiHexDigitLower ) )
            {
                context.Append( "ref:" ).Append( proof.Contract );
            }
            else
            {
                context.Append( "exact:" ).Append( hash );
            }
            metadata.Add( MetadataReference.CreateFromFile( path, reference.Properties ) );
        }
        var generated = Path.Combine( directory, "generated" );
        var sources = arguments.SourceFiles.Select( file => file.Path ).ToList();
        if ( Directory.Exists( generated ) )
        {
            var files = Directory.GetFiles( generated, "*.cs", SearchOption.AllDirectories );
            if ( files.Length > 0 )
            {
                fallback.Add( "source generators" );
                sources.AddRange( files.Order( StringComparer.Ordinal ) );
            }
        }
        var trees = new List<SyntaxTree>();
        var generatedDirectory = Path.Combine( project, "obj", "Debug", "net11.0" );
        foreach ( var file in sources )
        {
            var path = Path.GetFullPath( file, project );
            var tree = CSharpSyntaxTree.ParseText( File.ReadAllText( path ), arguments.ParseOptions, path );
            trees.Add( tree );
            var assemblyInfo = Path.GetDirectoryName( path ) == generatedDirectory && path.EndsWith( ".AssemblyInfo.cs", StringComparison.Ordinal );
            context.Append( '\0' ).Append( path ).Append( '\0' ).Append( assemblyInfo
                ? InspectionMetadata.Source( tree, revision ) : PackageVerifier.Hash( path ) );
        }
        var compilation = CSharpCompilation.Create( arguments.CompilationName, trees, metadata, arguments.CompilationOptions );
        if ( compilation.GetDiagnostics().Any( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error ) )
        {
            throw new InvalidDataException( "Could not reproduce the compiler model" );
        }
        return SymbolIndex.Create( compilation, SymbolIndex.Hash( context.ToString() ), fallback );
    }
}
