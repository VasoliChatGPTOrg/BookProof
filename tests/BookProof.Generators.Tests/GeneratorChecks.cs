using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Vipl.BookProof.Generators.Localization;
using Vipl.BookProof.Generators.Styling;
using Xunit;
using RoslynText = Microsoft.CodeAnalysis.Text.SourceText;

namespace Vipl.BookProof.Generators.Tests;

public sealed class GeneratorChecks
{
    // 22231631 (#521): generated accessors are stable and reject invalid catalog keys at compile time.
    [ Fact( DisplayName = "Catalog accessors are generated in key order only for catalogs with namespace and access metadata" ) ]
    public void OrdersCatalogKeysAndRequiresMetadata()
    {
        var output = GenerateCatalog( Catalog( "<data name='Zeta'><value>z</value></data><data name='Alpha'><value>a</value></data>" ) );
        Assert.Contains( "namespace Sample.Localization;", output );
        Assert.Contains( "internal static partial class Strings", output );
        const string first = "internal static string Alpha => Get();";
        const string last = "internal static string Zeta => Get();";
        Assert.Contains( first, output );
        Assert.Contains( last, output );
        Assert.True( output.IndexOf( first, StringComparison.Ordinal ) < output.IndexOf( last, StringComparison.Ordinal ) );
        Assert.DoesNotContain( "#error", output );
        Assert.Empty( GenerateCatalog( Catalog( "<data name='Alpha'><value>a</value></data>" ), access: null ) );
    }

    [ Fact( DisplayName = "Catalog generation turns invalid, duplicate, reserved, non-string and malformed entries into compile errors" ) ]
    public void RejectsInvalidCatalogEntries()
    {
        const string entries = "<data name='bad key'><value>x</value></data><data name='Get'><value>x</value></data>"
                               + "<data name='Same'><value>1</value></data><data name='Same'><value>2</value></data>"
                               + "<data name='Logo' type='System.Byte[], mscorlib'><value>AA==</value></data>";
        var output = GenerateCatalog( Catalog( entries ) );
        Assert.Contains( "#error Resource name 'bad key'", output );
        Assert.Contains( "#error Resource name 'Get'", output );
        Assert.Contains( "#error Resource name 'Same'", output );
        Assert.Contains( "#error Resource 'Logo' is not a string", output );
        Assert.DoesNotContain( "bad key =>", output );
        Assert.DoesNotContain( "string Get =>", output );
        Assert.Contains( "#error Strings.resx is not valid XML", GenerateCatalog( "<root><data name='Open'>" ) );
    }

    // eef8f745 and #663: the styled-property generator emits the same registrations from the packaged analyzer.
    [ Fact( DisplayName = "Styled properties are registered or shared with their declared modifiers, accessors, nullability and default" ) ]
    public void GeneratesRegisteredAndSharedProperties()
    {
        var output = GenerateStyledProperties( """
                                                       public partial class Owner
                                                       {
                                                           [ StyledProperty( DefaultMember = nameof( Empty ) ) ] public partial IReadOnlyList<int> Items { get; set; }
                                                           [ StyledProperty ] internal partial string? Label { get; private set; }
                                                           private static IReadOnlyList<int> Empty => [];
                                                       }

                                                       public partial class Sharer
                                                       {
                                                           [ StyledProperty( typeof( Owner ) ) ] public partial IReadOnlyList<int> Items { get; init; }
                                                       }
                                                       """ );
        const string list = "global::System.Collections.Generic.IReadOnlyList<int>";
        Assert.Contains( "namespace Sample;", output );
        Assert.DoesNotContain( "#error", output );
        Assert.Contains( $"public static readonly global::Avalonia.StyledProperty<{list}> ItemsProperty =", output );
        Assert.Contains( $"global::Avalonia.AvaloniaProperty.Register<global::Sample.Owner, {list}>( nameof( Items ), Empty );", output );
        Assert.Contains( "internal partial string? Label", output );
        Assert.Contains( "get => GetValue( LabelProperty );", output );
        Assert.Contains( "private set => SetValue( LabelProperty, value );", output );
        Assert.Contains( "global::Sample.Owner.ItemsProperty.AddOwner<global::Sample.Sharer>();", output );
        Assert.Contains( "init => SetValue( ItemsProperty, value );", output );
    }

    [ Fact( DisplayName = "Styled properties that are implemented, static, nested or defaulted from a field become compile errors" ) ]
    public void RejectsInvalidStyledProperties()
    {
        var output = GenerateStyledProperties( """
                                                       public partial class Control
                                                       {
                                                           [ StyledProperty ] public string? Implemented { get => null; set { } }
                                                           [ StyledProperty ] public static partial string? Shared { get; set; }
                                                           [ StyledProperty( DefaultMember = nameof( Fallback ) ) ] public partial string Text { get; set; }
                                                           private static readonly string Fallback = "";

                                                           public partial class Part
                                                           {
                                                               [ StyledProperty ] public partial string? Nested { get; set; }
                                                           }
                                                       }
                                                       """ );
        Assert.Contains( "#error Styled property 'Implemented' must be a partial instance property", output );
        Assert.Contains( "#error Styled property 'Shared' must be a partial instance property", output );
        Assert.Contains( "#error Default 'Fallback' of styled property 'Text' must be a static property or a constant.", output );
        Assert.Contains( "#error Styled property 'Nested' must be declared in a non-nested, non-generic class.", output );
        Assert.DoesNotContain( "StyledProperty<", output );
    }

    // #663: MSBuild must discover the analyzer asset and pass the catalog metadata at compilation time.
    [ Fact( DisplayName = "MSBuild loads the generator as an analyzer and compiles the generated accessor" ) ]
    public void CompilesGeneratedAccessor()
    {
        Assert.Equal( "Example", BuildStrings.Example );
    }

    /// <summary>
    /// The core library the sample compilations reference, found in the host's list of trusted platform assemblies (TD-75,
    /// #621) instead of through <see cref="System.Reflection.Assembly.Location"/>, which a single-file host leaves empty.
    /// </summary>
    private static readonly string CoreLibraryPath = ( ( string ) AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" )! )
        .Split( Path.PathSeparator )
        .Single( path => Path.GetFileName( path ) == typeof( object ).Assembly.GetName().Name + ".dll" );

    /// <summary>
    /// Runs the styled-property generator over declarations in namespace Sample and returns every generated source. The
    /// sample declares the attribute where the shared UI package declares it (#649), which is the name the generator reads.
    /// </summary>
    private static string GenerateStyledProperties( string declarations )
    {
        const string attribute = """
            namespace Vipl.BookProof.UI.Controls
            {
                [ System.AttributeUsage( System.AttributeTargets.Property ) ]
                internal sealed class StyledPropertyAttribute( System.Type? registeredBy = null ) : System.Attribute
                {
                    public System.Type? RegisteredBy { get; } = registeredBy;
                    public string? DefaultMember { get; set; }
                }
            }
            """;
        var source = attribute + "\nnamespace Sample\n{\nusing System.Collections.Generic;\nusing Vipl.BookProof.UI.Controls;\n" + declarations + "\n}\n";
        var parsing = new CSharpParseOptions( LanguageVersion.Latest );
        var compilation = CSharpCompilation.Create( "Styles",
            [ CSharpSyntaxTree.ParseText( source, parsing ) ],
            [ MetadataReference.CreateFromFile( CoreLibraryPath ) ],
            new( OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable ) );
        var driver = CSharpGeneratorDriver.Create( [ new StyledPropertyGenerator().AsSourceGenerator() ], parseOptions: parsing );
        return string.Concat( driver.RunGenerators( compilation ).GetRunResult().GeneratedTrees.Select( tree => tree.ToString() ) );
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
