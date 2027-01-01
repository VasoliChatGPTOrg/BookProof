using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Vipl.BookProof.ModuleBuild;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class SemanticImpactTests
{
    // #703. Only an independent type declaration is eligible for name-based filtering.
    [ Theory ]
    [ InlineData( "namespace A; public class Extra {}", "Extra" ) ]
    [ InlineData( "namespace A; public sealed record Extra(int Id);", "Extra" ) ]
    [ InlineData( "namespace A; public sealed record class Extra(int Id);", "Extra" ) ]
    [ InlineData( "namespace A; public record Extra(int Id);", null ) ]
    [ InlineData( "namespace A; public readonly record struct Extra(int Id);", "Extra" ) ]
    [ InlineData( "namespace A; public record struct Extra(int Id);", null ) ]
    [ InlineData( "namespace A; public readonly record struct Extra(int Id) : IExtra;", null ) ]
    [ InlineData( "namespace A; public enum Extra { One, Two }", "Extra" ) ]
    [ InlineData( "namespace A; public enum Extra { [Flag] One }", null ) ]
    [ InlineData( "namespace A; public enum Extra {", null ) ]
    [ InlineData( "namespace A; public interface Extra { int Read(); }", "Extra" ) ]
    [ InlineData( "namespace A; public interface Extra : IParent {}", null ) ]
    [ InlineData( "namespace A; public partial interface Extra {}", null ) ]
    [ InlineData( "namespace A; public interface Extra { [Flag] int Read(); }", null ) ]
    [ InlineData( "namespace A; public sealed partial record Extra(int Id);", null ) ]
    [ InlineData( "namespace A; public sealed record Extra(int Id) : Parent;", null ) ]
    [ InlineData( "namespace A; public sealed record Extra([property: Flag] int Id);", null ) ]
    [ InlineData( "namespace A; public sealed record Extra(int Id) { public int Read() => Id; }", null ) ]
    [ InlineData( "namespace A; public sealed record Extra(int Id)", null ) ]
    [ InlineData( "namespace A; public static class Extra { public const int Id = 1; public static int Read() => Id; }", "Extra" ) ]
    [ InlineData( "namespace A; public static class Extra { public static int Read(this int x) => x; }", null ) ]
    [ InlineData( "namespace A; public static class Extra { extension(int x) { public int Read() => x; } }", null ) ]
    [ InlineData( "namespace A; public static class Extra { [ModuleInitializer] internal static void Init() {} }", null ) ]
    [ InlineData( "namespace A; public static partial class Extra { }", null ) ]
    [ InlineData( "namespace A; public partial class Extra {}", null ) ]
    [ InlineData( "namespace A; public class Extra : Base {}", null ) ]
    [ InlineData( "global using System; namespace A; public class Extra {}", null ) ]
    [ InlineData( "namespace A; class Extra {} class Other {}", null ) ]
    public void OnlyIndependentTypeFilesCanBypassRecompilation( string source, string? expected ) =>
        Assert.Equal( expected, BindingSurface.StandaloneType( CSharpSyntaxTree.ParseText( source, cancellationToken: TestContext.Current.CancellationToken ) ) );

    // #703. A Debug index cannot prove that a type is unused in a Release-only branch.
    [ Fact ]
    public void ConditionalReferencesRequireFreshAnalysis() =>
        Assert.Contains( "conditional compilation", Index( """
            class App
            {
            #if !DEBUG
                private Extra field;
            #endif
            }
            """ ).Fallback );

    // #703, run 2507. PortableStorage has a local catalog. Unknown generators must still force fallback.
    [ Fact ]
    public void CatalogEvidenceRequiresTheExactGeneratedFileSet()
    {
        var project = Path.GetFullPath( Path.Combine( Repository.Root, "src", "BookProof.PortableStorage" ) );
        var generated = Path.Combine( project, "obj", "generated" );
        var output = Path.Combine( generated, "BookProof.Generators", "Vipl.BookProof.Generators.Localization.CatalogAccessorGenerator", "StorageErrors.g.cs" );
        const string catalog = "Localization/StorageErrors.resx";
        Assert.True( CompilerIndex.CatalogOutputs( project, generated, [ catalog ], [ output ], [] ) );
        Assert.False( CompilerIndex.CatalogOutputs( project, generated, [ catalog ], [], [] ) );
        Assert.False( CompilerIndex.CatalogOutputs( project, generated, [ catalog ], [ output, "Other.g.cs" ], [] ) );
        Assert.False( CompilerIndex.CatalogOutputs( project, generated, [ "../Localization/StorageErrors.resx" ], [ output ], [] ) );
        Assert.False( CompilerIndex.CatalogOutputs( project, generated, [ "Localization/StorageErrors.json" ], [ output ], [] ) );
    }

    // #703 and #675. BookModel in 2606 and BlockEditing in 2596 have both catalog and SDK regex output.
    [ Fact ]
    public void RegexOutputRequiresTheSdkProviderAndEveryCatalog()
    {
        var project = Path.GetFullPath( Path.Combine( Repository.Root, "src", "BookProof.BookModel" ) );
        var generated = Path.Combine( project, "obj", "generated" );
        const string assembly = "System.Text.RegularExpressions.Generator";
        var analyzer = Path.GetFullPath( Path.Combine( RuntimeEnvironment.GetRuntimeDirectory(), "../../../packs/Microsoft.NETCore.App.Ref",
            Environment.Version.ToString(), "analyzers/dotnet/cs", assembly + ".dll" ) );
        var catalog = Path.Combine( generated, "BookProof.Generators", "Vipl.BookProof.Generators.Localization.CatalogAccessorGenerator", "BookModelErrors.g.cs" );
        var regex = Path.Combine( generated, assembly, assembly + ".RegexGenerator", "RegexGenerator.g.cs" );
        var foreign = Path.Combine( project, assembly + ".dll" );

        Assert.True( Accepts( [ regex, catalog ], analyzer ) );
        Assert.False( Accepts( [ regex, catalog ] ) );
        Assert.False( Accepts( [ regex, catalog ], foreign ) );
        Assert.False( Accepts( [ regex, catalog ], analyzer, foreign ) );
        Assert.False( Accepts( [ regex ], analyzer ) );
        Assert.False( Accepts( [ catalog, "RegexGenerator.g.cs" ], analyzer ) );
        Assert.False( Accepts( [ catalog, regex, "Other.g.cs" ], analyzer ) );
        return;

        bool Accepts( string[] outputs, params string[] providers ) =>
            CompilerIndex.CatalogOutputs( project, generated, [ "Localization/BookModelErrors.resx" ], outputs, providers );
    }

    private static readonly string CoreLibraryPath = Path.Combine( RuntimeEnvironment.GetRuntimeDirectory(), typeof( object ).Assembly.GetName().Name + ".dll" );

    // #703. Expression bodies do not change the declaration. Optional parameter defaults do affect callers.
    [ Fact ]
    public void ContractsAndImplementationHaveDifferentInputs()
    {
        var before = Read( "1", "1" );
        var body = Read( "1", "2" );
        var contract = Read( "2", "1" );
        Assert.Equal( before.Id, body.Id );
        Assert.Equal( before.Contract, body.Contract );
        Assert.NotEqual( before.Implementation, body.Implementation );
        Assert.NotEqual( before.Contract, contract.Contract );
        return;

        static SymbolFingerprint Read( string parameter, string body ) =>
            Assert.Single( Index( $"public class A {{ public int Value(int x = {parameter}) => {body}; }}" ).Symbols,
                item => item.Id.Contains( "M:A.Value", StringComparison.Ordinal ) );
    }

    // #675 and #703. A dialog setter restricted to initialization changes the binary contract of derived views.
    [ Fact ]
    public void InitOnlySetterInvalidatesConsumers()
    {
        var mutable = Index( "public class View { public bool Resize { get; protected set; } }" );
        var initial = Index( "public class View { public bool Resize { get; protected init; } }" );
        var before = Assert.Single( mutable.Symbols, symbol => symbol.Id.EndsWith( "P:View.Resize", StringComparison.Ordinal ) );
        var after = Assert.Single( initial.Symbols, symbol => symbol.Id == before.Id );
        Assert.NotEqual( before.Contract, after.Contract );
    }

    // #703. A newly applicable overload or an extension method can change binding without editing the caller.
    [ Fact ]
    public void IndexIncludesOverloadCandidatesAndReducedExtensionOrigin()
    {
        var index = Index( """
            internal static class Extensions
            {
                public static int Read(this Consumer value) => 0;
            }
            internal class Consumer
            {
                private int Select(int x) => 1;
                private int Select(string x) => 2;
                public int Use() => Select(this.Read());
            }
            """ );
        var use = Assert.Single( index.Symbols, item => item.Id.EndsWith( "M:Consumer.Use", StringComparison.Ordinal ) );
        Assert.Contains( "Sample/M:Consumer.Select(System.Int32)", use.Dependencies );
        Assert.Contains( "Sample/M:Consumer.Select(System.String)", use.Dependencies );
        Assert.Contains( "Sample/M:Extensions.Read(Consumer)", use.Dependencies );
        Assert.Contains( index.Symbols, item => item.Accessibility == "Internal" );
    }

    // #703. Runtime dispatch has dependencies beyond the compiler member graph.
    [ Fact ]
    public void DynamicBindingDisablesReuse() =>
        Assert.Contains( "dynamic binding", Index( "class A { void Run(dynamic receiver) => receiver.Foo(); }" ).Fallback );

    // #703. Exercise the Csc response parser without a second build. Changed compiler options must break a hit.
    [ Fact ]
    public void ReplayTracksEffectiveCompilerInputs()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = directory.FullName;
            File.WriteAllText( Path.Combine( path, "Example.cs" ), "public sealed class Example {}" );
            var first = Read( "DEBUG" );
            var second = Read( "DEBUG,TRACE" );
            Assert.NotEqual( first.Context, second.Context );
            Assert.Equal( Assert.Single( first.Symbols ).Id, Assert.Single( second.Symbols ).Id );

            SymbolIndex Read( string constants )
            {
                File.WriteAllLines( Path.Combine( path, "compiler.rsp" ),
                    [ "/target:library", "/out:Sample.dll", $"/define:{constants}", $"/reference:{CoreLibraryPath}", "Example.cs" ] );
                return CompilerIndex.Read( path, path, new Dictionary<string, ReferenceProof>( StringComparer.Ordinal ), string.Empty );
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #703. Only a recognized SDK source revision can vary across equivalent scoped analysis runs.
    [ Fact ]
    public void RevisionNormalizationRetainsVersionAndUnrecognizedValues()
    {
        var first = new string( 'a', 40 );
        var second = new string( 'b', 40 );
        Assert.Equal( Hash( "1", first, first ), Hash( "1", second, second ) );
        Assert.NotEqual( Hash( "1", first, first ), Hash( "2", second, second ) );
        Assert.NotEqual( Hash( "1", first, first ), Hash( "1", first, second ) );
        return;

        static string Hash( string version, string suffix, string revision ) => InspectionMetadata.Source(
            CSharpSyntaxTree.ParseText( $"[assembly: System.Reflection.AssemblyInformationalVersionAttribute(\"{version}+{suffix}\")]" ), revision );
    }

    // #703. Never equate a stale reference assembly with a different packed implementation.
    [ Fact ]
    public void ReferenceEvidenceRequiresThePackedBinary()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            const string asset = "lib/net11.0/Sample.dll";
            var module = new Module( "Sample", "1.0.0", "test", "Sample.csproj", [ asset ], [], new Dictionary<string, string>() );
            var package = Path.Combine( directory.FullName, module.FileName );
            var reference = Path.Combine( directory.CreateSubdirectory( "obj/Release/net11.0/ref" ).FullName, "Sample.dll" );
            var implementation = Path.Combine( directory.CreateSubdirectory( "bin/Release/net11.0" ).FullName, "Sample.dll" );
            File.Copy( Path.Combine( RuntimeEnvironment.GetRuntimeDirectory(), "System.Runtime.dll" ), reference );
            File.Copy( reference, implementation );
            using ( var archive = ZipFile.Open( package, ZipArchiveMode.Create ) )
            {
                archive.CreateEntryFromFile( implementation, asset );
            }

            var proof = ReferenceProof.Read( directory.FullName, module, package, string.Empty );
            var localized = module with
            {
                Assets = [ asset, "lib/net11.0/sr-Latn/Sample.resources.dll", "lib/net11.0/sr-Cyrl/Sample.resources.dll" ]
            };
            Assert.NotNull( ReferenceProof.Read( directory.FullName, localized, package, string.Empty ) );
            Assert.Null( ReferenceProof.Read( directory.FullName, module with
            {
                Assets = [ asset, "lib/net11.0/Extra.dll" ]
            }, package, string.Empty ) );
            Assert.NotNull( proof );
            Assert.Equal( PackageVerifier.Hash( implementation ), proof.Implementation );
            File.WriteAllText( implementation, "changed" );
            Assert.Null( ReferenceProof.Read( directory.FullName, module, package, string.Empty ) );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #703. Compare reuse with a clean consumer build, including a default embedded in the caller's IL.
    [ Theory ]
    [ InlineData( "namespace Api; public class Extra {}" ) ]
    [ InlineData( "namespace Api; public enum Extra { One, Two }" ) ]
    [ InlineData( "namespace Api; public interface Extra { int Read(); }" ) ]
    [ InlineData( "namespace Api; public readonly record struct Extra(int Id);" ) ]
    [ InlineData( "namespace Api; public sealed record Extra(int Id);" ) ]
    public void ReusableConsumerMatchesCleanBuildUntilAnImportedDefaultChanges( string declaration )
    {
        var cancellation = TestContext.Current.CancellationToken;
        var core = MetadataReference.CreateFromFile( CoreLibraryPath );
        var options = new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary, deterministic: true );
        var addition = CSharpSyntaxTree.ParseText( declaration, cancellationToken: cancellation );
        Assert.Equal( "Extra", BindingSurface.StandaloneType( addition ) );

        var reused = BuildConsumer( 1, 1 );
        Assert.Equal( reused, BuildConsumer( 1, 2 ) );
        Assert.Equal( reused, BuildConsumer( 1, 1, addition ) );
        Assert.NotEqual( reused, BuildConsumer( 2, 1 ) );
        return;

        byte[] BuildConsumer( int defaultValue, int increment, SyntaxTree? extra = null )
        {
            var source = CSharpSyntaxTree.ParseText(
                $"namespace Api; public static class Source {{ public static int Read(int value = {defaultValue}) => value + {increment}; }}",
                cancellationToken: cancellation );
            var producer = CSharpCompilation.Create( "Producer", [ source ], [ core ], options );
            if ( extra is not null )
            {
                producer = producer.AddSyntaxTrees( extra );
            }
            var reference = MetadataReference.CreateFromImage( Emit( producer ) );
            var client = CSharpSyntaxTree.ParseText( "public class Client { public int Value() => Api.Source.Read(); }",
                cancellationToken: cancellation );
            return Emit( CSharpCompilation.Create( "Client", [ client ], [ core, reference ], options ) );
        }
    }

    // #703, run 2704. An unchanged consumer must bind against both versions. An unused verified reference
    // can change independently, but a consumed constant, a missing proof or a compiler error cannot.
    [ Fact ]
    public void OnlyUnusedVerifiedReferencesCanChangeWithoutInvalidatingSourceInspection()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = directory.FullName;
            var file = Path.Combine( path, "Producer.dll" );
            File.WriteAllLines( Path.Combine( path, "compiler.rsp" ),
                [ "/target:library", "/out:Consumer.dll", $"/reference:{CoreLibraryPath}", $"/reference:{file}", "Consumer.cs" ] );
            const string unused = "public class Consumer {}";
            const string used = "public class Consumer { public int Read() => Api.Value; }";
            const string overload = "public static class Local { public static int Read(this object item) => 0; public static int Call() => (1).Read(); }";
            Assert.Equal( Read( unused, 1 ), Read( unused, 2 ) );
            // #703, run 2829. The diagnostic segments must leave the key intact and isolate metadata changes.
            var before = new Dictionary<string, string>( StringComparer.Ordinal );
            var after = new Dictionary<string, string>( StringComparer.Ordinal );
            Assert.Equal( Read( used, 1 ), Read( used, 1, parts: before ) );
            Assert.NotEqual( Read( used, 1 ), Read( used, 2, parts: after ) );
            Assert.Equal( [ "options", "analyzers", "references", "sources" ], before.Keys );
            Assert.Equal( [ "references" ], before.Keys.Where( key => before[ key ] != after[ key ] ) );
            Assert.NotEqual( Read( overload, 1 ), Read( overload, 1, extra: "public static int Read(this int item) => item;" ) );
            Assert.NotEqual( Read( unused, 1, false ), Read( unused, 2, false ) );
            Assert.Throws<InvalidDataException>( () => Read( "public class Consumer : Missing {}", 1 ) );

            string Read( string consumer, int value, bool verified = true, string extra = "", Dictionary<string, string>? parts = null )
            {
                var source = CSharpSyntaxTree.ParseText( $"public static class Api {{ public const int Value = {value}; {extra} }}",
                    cancellationToken: TestContext.Current.CancellationToken );
                var producer = CSharpCompilation.Create( "Producer", [ source ], [ MetadataReference.CreateFromFile( CoreLibraryPath ) ],
                    new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary, deterministic: true ) );
                File.WriteAllBytes( file, Emit( producer ) );
                File.WriteAllText( Path.Combine( path, "Consumer.cs" ), consumer );
                var proofs = new Dictionary<string, ReferenceProof>( StringComparer.Ordinal );
                if ( verified )
                {
                    proofs.Add( "Producer.dll", new( "Producer.dll", PackageVerifier.Hash( file ), InspectionMetadata.Reference( file, string.Empty ) ) );
                }
                return CompilerIndex.Read( path, path, proofs, string.Empty, parts: parts ).Context;
            }
        }
        finally
        {
            directory.Delete( true );
        }
    }

    private static byte[] Emit( CSharpCompilation compilation )
    {
        using var stream = new MemoryStream();
        var result = compilation.Emit( stream, cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( result.Success, string.Join( Environment.NewLine, result.Diagnostics ) );
        return stream.ToArray();
    }

    private static SymbolIndex Index( string source ) => SymbolIndex.Create( CSharpCompilation.Create( "Sample",
        [ CSharpSyntaxTree.ParseText( source ) ], [ MetadataReference.CreateFromFile( CoreLibraryPath ) ],
        new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary ) ),
        "fixture",
        [] );
}
