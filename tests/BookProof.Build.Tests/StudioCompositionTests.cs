using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class StudioCompositionTests
{
    private const string Lexicon = "Vipl.BookProof.Lexicon.DictionaryModule";
    private const string References = "Vipl.BookProof.References.ReferencesModule";
    private const string Zotero = "Vipl.BookProof.Zotero.ZoteroModule";

    // EditorSurfaces is a module of the hosts since #649: it gives them the looks of its panes.
    private static readonly string[] Services =
    [
        "Ribbon", "Automation", "Navigation", "Proofing", "RichContent", "Review", "Synchronization",
        "EpubStructure", "PdfEvidence", "PrintSetup", "Publishing", "DocumentSurfaces", "EditorSurfaces",
        "SourceEditing", "Shell", "Formatting", "Reading", "Findings"
    ];

    private static readonly string[] Workspaces =
    [
        "Edit", "Compare", "Reading", "Print", "Structure", "Review", "Publishing", "Styles",
        "References", "Accessibility", "Automation", "Designer"
    ];

    private static readonly string[] Required = [ .. Services.Select( name => $"Vipl.BookProof.{name}.{name}Module" ) ];
    private static readonly string[] Layouts = [ .. Workspaces.Select( name =>
        $"Vipl.BookProof.Workspaces.{( name == "Structure" ? "BookStructure" : name )}.{name}WorkspaceModule" ) ];
    private static readonly string[] Full = [ .. Required, .. Layouts, Lexicon, References, Zotero ];

    // #645 and #646. The offline command inventory follows imports in order. Handwritten startup only uses contracts.
    [ Fact ]
    public void StartupDependsOnTheModuleContract()
    {
        var directory = Repository.Source( "App", "Startup" );
        Assert.Equal( Full, ImportedModules( Path.Combine( directory, "StudioModules.targets" ) ) );
        var concrete = Full.Select( name => name.Split( '.' )[ ^ 1 ] ).ToHashSet( StringComparer.Ordinal );
        foreach ( var file in Directory.EnumerateFiles( directory, "*.cs", SearchOption.AllDirectories ) )
        {
            var source = SyntaxFactory.ParseCompilationUnit( File.ReadAllText( file ) );
            Assert.DoesNotContain( source.DescendantTokens(), token => concrete.Contains( token.ValueText ) );
        }
    }

    // #645, #647, #659 and #683. Reuse one output per host to detect stale constructors when changing editions.
    // Edit and Compare stay installed for mode fallback even when every workspace switch is off.
    [ Theory ]
    [ InlineData( "App" ) ]
    [ InlineData( "SingleView" ) ]
    public async Task HostsComposeOnlyEnabledModules( string host )
    {
        var directory = Directory.CreateTempSubdirectory( "studio-modules-" );
        try
        {
            Task<string[]> ManifestAsync( params string[] disabled ) => GenerateAsync( host, directory.FullName, disabled );
            Assert.Equal( Full, await ManifestAsync() );
            Assert.Equal( Full.Except( [ "Vipl.BookProof.Publishing.PublishingModule", "Vipl.BookProof.Workspaces.Publishing.PublishingWorkspaceModule" ] ),
                await ManifestAsync( "Publishing" ) );
            Assert.Equal( Full[ .. ^ 1 ], await ManifestAsync( "Zotero" ) );
            Assert.Equal( Full[ .. ^ 2 ], await ManifestAsync( "References" ) );
            Assert.Equal( Full[ .. ^ 3 ], await ManifestAsync( "References", "Lexicon" ) );
            var switches = Workspaces.Select( name => name + "Workspace" ).ToArray();
            Assert.Equal( Required.Concat( Layouts.Take( 2 ) ), await ManifestAsync( [ "References", "Lexicon", .. switches ] ) );
            for ( var index = 0; index < switches.Length; index ++ )
            {
                var expected = index < 2 ? Full : [ .. Full.Where( module => module != Layouts[ index ] ) ];
                Assert.Equal( expected, await ManifestAsync( switches[ index ] ) );
            }
            Assert.Equal( Full, await ManifestAsync() );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    private static IEnumerable<string> ImportedModules( string file )
    {
        foreach ( var item in XDocument.Load( file ).Descendants() )
        {
            if ( item.Name == "Import" )
            {
                foreach ( var name in ImportedModules( Path.Combine( Path.GetDirectoryName( file )!, item.Attribute( "Project" )!.Value ) ) )
                {
                    yield return name;
                }
            }
            else if ( item.Attribute( "StudioModule" ) is { } module )
            {
                yield return module.Value;
            }
        }
    }

    private static async Task<string[]> GenerateAsync( string host, string directory, string[] disabled )
    {
        var items = await Repository.ItemsAsync( host, "Compile,BookProofModuleReference",
            [ "-p:TargetFramework=net11.0", $"-p:IntermediateOutputPath={directory}/", "-t:GenerateStudioModules",
                .. disabled.Select( feature => $"-p:BookProofInclude{feature}=false" ) ] );
        var file = Path.Combine( directory, "FullStudioModules.g.cs" );
        Assert.Single( items.GetProperty( "Compile" ).EnumerateArray(), item => item.GetProperty( "FullPath" ).GetString() == file );
        var syntax = SyntaxFactory.ParseCompilationUnit( await File.ReadAllTextAsync( file, TestContext.Current.CancellationToken ) );
        var modules = syntax.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Select( creation => QualifiedName( creation.Type ) ).ToArray();
        var references = items.GetProperty( "BookProofModuleReference" ).EnumerateArray();
        Assert.Equal( references.Where( item => item.TryGetProperty( "StudioModule", out _ ) ).Select( item => item.GetProperty( "StudioModule" ).GetString() ), modules );
        List<string> adapters = [ "Vipl.BookProof.App.Shell.Ribbon.RibbonHost" ];
        if ( modules.Contains( References ) )
        {
            adapters.Add( "Vipl.BookProof.App.References.ReferenceDialogs" );
        }
        if ( modules.Contains( Zotero ) )
        {
            adapters.Add( "Vipl.BookProof.App.References.ZoteroDialogs" );
        }
        var registrations = syntax.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where( member => member.Name.Identifier.ValueText == "Register" );
        Assert.Equal( adapters, registrations.Select( member => QualifiedName( member.Expression ) ) );
        return modules;
    }

    private static string QualifiedName( ExpressionSyntax expression )
    {
        var name = expression.ToString();
        Assert.StartsWith( "global::", name );
        return name[ "global::".Length .. ];
    }
}
