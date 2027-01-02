using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

// #667. Preserve the first-party namespace, assembly and generator checks from tests/ci/test_namespaces.py.
public sealed partial class NamespaceTests
{
    private const string Prefix = "Vipl.";
    // #659 (build 1182), #655 and #660 (build 1805). Responsibility folders must not create extra namespaces.
    [ Theory ]
    // #681. The validation workflow stays in the public Findings namespace.
    // #643, build 2182. Extracted domains keep their public namespace as source folders change.
    [ InlineData( "App" ) ]
    [ InlineData( "BookModel" ) ]
    [ InlineData( "Markup" ) ]
    [ InlineData( "Projects" ) ]
    [ InlineData( "ReviewEngine" ) ]
    [ InlineData( "SourceModel" ) ]
    [ InlineData( "StyleEngine" ) ]
    [ InlineData( "WorkspaceModel" ) ]
    [ InlineData( "Findings" ) ]
    [ InlineData( "References" ) ]
    [ InlineData( "Reading" ) ]
    [ InlineData( "SourceEditing" ) ]
    // #675, build 2256. Keep the three other regrouped packages under the same namespace check.
    [ InlineData( "EditorSurfaces" ) ]
    [ InlineData( "Proofing" ) ]
    [ InlineData( "RichContent" ) ]
    // #675. Checks 3028 found five root declarations under Mapping with no namespace settings.
    [ InlineData( "DocumentNavigation" ) ]
    public void RootTypesKeepTheirNamespaceInResponsibilityFolders( string module )
    {
        var project = "BookProof." + module;
        var directory = Source( module, "" );
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var settings = Path.Combine( directory, project + ".csproj.DotSettings" );
        var entries = module == "DocumentNavigation" && !File.Exists( settings ) ? [] : XDocument.Load( settings ).Root!.Elements();
        var skipped = entries
            .Where( entry => entry.Value == "True" )
            .Select( entry => ( string? ) entry.Attribute( xaml + "Key" ) )
            .ToHashSet();
        foreach ( var file in Files( "*.cs" ).Where( path => Path.GetDirectoryName( path )!.StartsWith( directory, StringComparison.Ordinal ) ) )
        {
            var relative = Path.GetRelativePath( directory, file );
            if ( Parse( module, relative ).Members.OfType<BaseNamespaceDeclarationSyntax>().All( item => item.Name.ToString() != Prefix + project ) )
                continue;
            for ( var folder = Path.GetDirectoryName( relative ); !string.IsNullOrEmpty( folder ); folder = Path.GetDirectoryName( folder ) )
            {
                var key = folder.ToLowerInvariant().Replace( Path.DirectorySeparatorChar.ToString(), "_005C", StringComparison.Ordinal );
                Assert.Contains( $"/Default/CodeInspection/NamespaceProvider/NamespaceFoldersToSkip/={key}/@EntryIndexedValue", skipped );
            }
        }
    }

    [ Fact ]
    public void ProjectsPrefixNamespacesAndKeepAssemblyNames()
    {
        var shared = XDocument.Load( Path.Combine( Root, "Directory.Build.props" ) ).Descendants( "RootNamespace" ).First().Value;
        Assert.Equal( "Vipl.$(MSBuildProjectName)", shared );
        Assert.All( Files( "*.csproj" ),
            file =>
        {
            var project = XDocument.Load( file );
            var name = Path.GetFileNameWithoutExtension( file );
            var effective = ( project.Descendants( "RootNamespace" ).FirstOrDefault()?.Value ?? shared )
                .Replace( "$(MSBuildProjectName)", name, StringComparison.Ordinal );
            Assert.DoesNotContain( "$(", effective );
            Assert.StartsWith( Prefix, effective );
            Assert.False( effective.StartsWith( Prefix + Prefix, StringComparison.Ordinal ) );
            var assembly = project.Descendants( "AssemblyName" ).FirstOrDefault()?.Value ?? name;
            Assert.False( assembly.StartsWith( Prefix, StringComparison.Ordinal ) );
            Assert.All( project.Descendants( "AdditionalFiles" ).Attributes( "CatalogNamespace" ), item => Assert.StartsWith( Prefix, item.Value ) );
        } );
    }

    // #667. Parse actual declarations, including records and delegates. Generator fixtures can contain arbitrary source text.
    [ Fact ]
    public void OnlyProgramsMayDeclareGlobalTypes()
    {
        Assert.All( Files( "*.cs" ),
            file =>
        {
            var unit = SyntaxFactory.ParseCompilationUnit( File.ReadAllText( file ) );
            Assert.All( unit.Members.OfType<BaseNamespaceDeclarationSyntax>(), item => Assert.StartsWith( Prefix, item.Name.ToString() ) );
            if ( !unit.Members.OfType<GlobalStatementSyntax>().Any() )
            {
                Assert.DoesNotContain( unit.Members, member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax );
            }
            foreach ( var text in unit.GetText().Lines.Select( line => line.ToString() ) )
            {
                if ( !text.Contains( "InternalsVisibleTo", StringComparison.Ordinal ) )
                {
                    Assert.DoesNotMatch( StaleReference(), text );
                }
            }
        } );
    }

    // Keep the legacy text guard for generated snippets and inactive conditional branches.
    [ GeneratedRegex( @"(?<![\w./\\-])BookProof\.(?:Core|App|Generators|SingleView|Browser|Android|iOS)\.[A-Z]" ) ]
    private static partial Regex StaleReference();

    [ Fact ]
    public void MarkupUsesPrefixedClassesAndNamespaceMappings()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        Assert.All( Files( "*.axaml" ),
            file =>
        {
            foreach ( var attribute in XDocument.Load( file ).Descendants().Attributes() )
            {
                if ( attribute.Name == xaml + "Class" )
                {
                    Assert.False( attribute.Value.StartsWith( "BookProof", StringComparison.Ordinal ) );
                }
                Assert.DoesNotContain( "using:BookProof", attribute.Value );
                Assert.DoesNotContain( "clr-namespace:BookProof", attribute.Value );
            }
        } );
    }
}
