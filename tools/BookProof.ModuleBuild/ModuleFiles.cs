using System.Xml.Linq;

namespace Vipl.BookProof.ModuleBuild;

internal static class ModuleFiles
{
    private const string Enabled = "'$(BookProofUsePrebuiltModules)' == 'true'";
    private const string SourcesName = "nuget.config";
    private const string Identity = "'%(BookProofModuleReference.Identity)' != ''";

    internal static void Write( string root, string work, ModulePlan plan )
    {
        Directory.CreateDirectory( work );
        Versions( plan ).Save( Path.Combine( work, "ModuleVersions.props" ) );
        References( plan ).Save( Path.Combine( work, "ModuleReferences.targets" ) );
        Sources().Save( Path.Combine( work, SourcesName ) );
        var removed = plan.Modules
            .Select( entry => entry.Project )
            .Concat( plan.Modules.SelectMany( item => item.Tests ).Select( test => test.Project ) )
            .Concat( plan.Contracts.Select( entry => entry.Project ) )
            .ToHashSet( StringComparer.Ordinal );
        var solution = XElement.Load( Path.Combine( root, "BookProof.slnx" ) );
        foreach ( var item in solution.Descendants( "Project" ).ToArray() )
        {
            var project = item.Attribute( "Path" )!.Value.Replace( '\\', '/' );
            if ( removed.Contains( project ) )
            {
                item.Remove();
            }
            else
            {
                item.SetAttributeValue( "Path", "../../" + project );
            }
        }
        var destination = Path.Combine( work, "BookProof.Integrated.slnx" );
        solution.Save( destination );
        var settings = Path.Combine( root, "BookProof.slnx.DotSettings" );
        if ( File.Exists( settings ) )
        {
            File.Copy( settings, destination + ".DotSettings", true );
        }
    }

    // #663. NuGet takes an exact version from whichever source answers first. Package source mapping keeps a foreign
    // archive with the name and version of a module out of the tests that produce its evidence.
    private static XElement Sources()
    {
        return new XElement( "configuration",
            new XElement( "packageSources", Add( "bookproof-modules", "feed" ), Add( "nuget.org", "https://api.nuget.org/v3/index.json" ) ),
            new XElement( "packageSourceMapping", Map( "bookproof-modules", "BookProof.Module.*" ), Map( "nuget.org", "*" ) ) );

        static XElement Add( string key, string value ) => new( "add", new XAttribute( "key", key ), new XAttribute( "value", value ) );

        static XElement Map( string key, string pattern ) =>
            new( "packageSource", new XAttribute( "key", key ), new XElement( "package", new XAttribute( "pattern", pattern ) ) );
    }

    private static string FullPath( Module module ) =>
        $"$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '../../{module.Project}'))";

    private static string Building( string id ) => $"'$(BookProofBuildingModule)' == '{id}'";

    private static XElement Versions( ModulePlan plan )
    {
        var project = new XElement( "Project",
            new XElement( "PropertyGroup",
                new XElement( "BookProofUsePrebuiltModules", new XAttribute( "Condition", "'$(BookProofUsePrebuiltModules)' == ''" ), "true" ),
                new XElement( "RestoreConfigFile", new XAttribute( "Condition", Enabled ), "$(MSBuildThisFileDirectory)" + SourcesName ) ) );
        foreach ( var module in plan.Modules )
        {
            var producing = $"{Building( module.Id )} And '$(MSBuildProjectFullPath)' == {FullPath( module )}";
            project.Add( new XElement( "PropertyGroup",
                new XAttribute( "Condition", producing ),
                new XElement( "PackageId", module.Id ),
                new XElement( "PackageVersion", module.Version ),
                new XElement( "RepositoryUrl", PackageVerifier.RepositoryUrl ),
                new XElement( "PackageReadmeFile", Path.GetFileName( PackageVerifier.Readme ) ) ) );
            project.Add( new XElement( "ItemGroup",
                new XAttribute( "Condition", producing ),
                PackageVerifier.Documents.Select( document => new XElement( "None",
                    new XAttribute( "Include", "$(MSBuildThisFileDirectory)../../" + document ),
                    new XAttribute( "Pack", "true" ), new XAttribute( "PackagePath", "/" ) ) ) ) );
        }
        return project;
    }

    private static XElement Error( string condition, string message ) =>
        new( "Error", new XAttribute( "Condition", condition ), new XAttribute( "Text", message ) );

    private static XElement References( ModulePlan plan )
    {
        var items = new XElement( "ItemGroup", new XAttribute( "Condition", Enabled ) );
        var guard = new XElement( "Target",
            new XAttribute( "Name", "BookProofValidateModuleReferences" ),
            new XAttribute( "BeforeTargets", "CollectPackageReferences;PrepareForBuild" ),
            new XAttribute( "Condition", Enabled ),
            Error( $"'%(BookProofModuleReference.BookProofResolvedModule)' != 'true' And {Identity}",
                "Unregistered prebuilt module %(BookProofModuleReference.Identity)" ),
            Error( $"'$(BookProofBuildingModule)' != '' And {Identity} And '%(BookProofModuleReference.BookProofAllowedDependency)' != 'true'",
                "Undeclared module dependency: $(BookProofBuildingModule) -> %(BookProofModuleReference.Identity)" ) );
        foreach ( var module in plan.Modules )
        {
            var consumers = plan.Modules.Where( item => item.ResolvedDependencies.ContainsKey( module.Id ) ).Select( item => Building( item.Id ) );
            var contracts = plan.Contracts.Where( item => item.Dependencies.Contains( module.Id, StringComparer.OrdinalIgnoreCase ) )
                .Select( item => Building( "contract." + item.Id ) );
            var allowed = consumers.Concat( contracts ).Append( $"({Building( module.Id )} And '$(BookProofModulePackageTest)' == 'true')" );
            items.Add( new XElement( "BookProofModuleReference",
                new XAttribute( "Update", module.Id ),
                new XElement( "Version", $"[{module.Version}]" ),
                new XElement( "BookProofResolvedModule", "true" ),
                new XElement( "BookProofAllowedDependency", new XAttribute( "Condition", string.Join( " Or ", allowed ) ), "true" ) ) );
            guard.Add( Error( $"'%(PackageReference.Identity)' == '{module.Id}' And '%(PackageReference.BookProofResolvedModule)' != 'true'",
                $"Use the locked BookProofModuleReference for {module.Id}" ) );
            guard.Add( Error( $"'%(ProjectReference.FullPath)' == {FullPath( module )}",
                $"Use BookProofModuleReference instead of ProjectReference for {module.Id}" ) );
        }
        items.Add( new XElement( "PackageReference", new XAttribute( "Include", "@(BookProofModuleReference)" ) ) );
        return new XElement( "Project", items, guard );
    }
}
