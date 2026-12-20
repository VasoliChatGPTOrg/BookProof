using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class EditionBoundaryTests
{
    private const string Prefix = "BookProof.Module.";

    private static Dictionary<string, XElement> References( string relative ) =>
        XElement.Load( Path.Combine( Repository.Root, relative ) ).Descendants( "BookProofModuleReference" )
            .Where( element => element.Attribute( "Include" ) is not null )
            .ToDictionary( element => ( string ) element.Attribute( "Include" )! );

    // #671, #672. The reading contract and edition must agree on every runtime dependency and constructor.
    [ Fact ]
    public void ReaderHasOnlyReadingDependencies()
    {
        using var registry = Repository.OpenModuleRegistry();
        var modules = registry.RootElement.GetProperty( "modules" ).EnumerateArray().ToDictionary( item => item.GetProperty( "id" ).GetString()! );
        var contract = registry.RootElement.GetProperty( "contracts" ).EnumerateArray().Single( item =>
            item.GetProperty( "id" ).GetString() == "reading-edition" );
        var reader = References( "build/editions/Reading.targets" );
        var studio = References( "src/BookProof.App/Startup/StudioModules.targets" );
        string[] names = [ "Core",
            "Composition",
            "UI",
            "Ribbon.Contracts",
            "Ribbon.Session",
            "Ribbon",
            "DocumentNavigation",
            "EpubNavigation",
            "DocumentSurfaces",
            "Preferences",
            "Shell",
            "Reading",
            "Workspaces.Reading",
            "PortableStorage",
            "BookModel",
            "SourceModel",
            "Projects",
            "WorkspaceModel",
            "Markup",
            "Validation",
            "Projection",
            "TextComparison",
            "DocumentModel" ];
        Assert.Equal( names.Select( name => Prefix + name ).Order(), reader.Keys.Order() );
        Assert.Equal( reader.Keys.Order(), contract.GetProperty( "dependencies" ).EnumerateArray().Select( item => item.GetString() ).Order() );
        foreach ( var ( id, reference ) in reader )
        {
            var module = modules[ id ];
            Assert.Equal( "$(MSBuildThisFileDirectory)../../" + module.GetProperty( "project" ).GetString(), ( string? ) reference.Attribute( "ProjectPath" ) );
            // #643. The CI graph includes test fixtures. Only production references ship with the reader.
            var production = References( module.GetProperty( "project" ).GetString()! );
            Assert.All( production.Keys, dependency => Assert.Contains( dependency, reader.Keys.Append( Prefix + "Generators" ) ) );
        }
        foreach ( var name in new[]
        {
            "Reading", "Workspaces.Reading", "Shell", "DocumentSurfaces", "Ribbon"
        } )
        {
            var registration = ( string? ) studio[ Prefix + name ].Attribute( "StudioModule" );
            Assert.False( string.IsNullOrEmpty( registration ) );
            Assert.Equal( registration, ( string? ) reader[ Prefix + name ].Attribute( "StudioModule" ) );
        }
    }

    // #659 and #603. Desktop credential storage follows the optional Zotero provider exclusively.
    [ Fact ]
    public void CredentialStoreFollowsOnlyTheDesktopProvider()
    {
        const string package = Prefix + "Zotero.Desktop";
        var desktop = References( "src/BookProof.App/BookProof.App.csproj" );
        var provider = XElement.Load( Repository.Source( "App", "References/ZoteroFeature.targets" ) ).Element( "ItemGroup" )!;
        var condition = ( string? ) provider.Attribute( "Condition" );
        Assert.False( string.IsNullOrEmpty( condition ) );
        Assert.Equal( condition, ( string? ) desktop[ package ].Attribute( "Condition" ) );
        foreach ( var path in new[]
        {
            "src/BookProof.SingleView/BookProof.SingleView.csproj", "src/BookProof.App/Startup/StudioModules.targets", "build/editions/Reading.targets"
        } )
        {
            Assert.DoesNotContain( package, References( path ).Keys );
        }
    }

    // #663 and #667. Keep tests requiring the external renderer out of Core.
    [ Fact ]
    public void CoreTestsDoNotBuildThePrintEngine()
    {
        const string core = "tests/BookProof.Core.Tests/BookProof.Core.Tests.csproj";
        Assert.Equal( Prefix + "Core", Assert.Single( References( core ).Keys ) );
        var fixtures = XElement.Load( Path.Combine( Repository.Root, core ) ).Descendants( "ProjectReference" );
        Assert.Empty( fixtures );
        Assert.Equal( [ Prefix + "BookModel", Prefix + "Core", Prefix + "Print", Prefix + "SourceModel" ], References( "tests/BookProof.Print.Tests/BookProof.Print.Tests.csproj" ).Keys.Order() );
    }
}
