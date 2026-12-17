using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class DesktopEditionTests
{
    // #645 and #659. Only the provider and its native credentials disappear from the offline desktop.
    [ Fact ]
    public async Task OfflineDesktopKeepsLocalReferenceDialogs()
    {
        var full = await DesktopAsync();
        var offline = await DesktopAsync( "-p:BookProofIncludeZotero=false" );
        Assert.Equal( [ "BookProof.Module.Zotero", "BookProof.Module.Zotero.Desktop" ], full.Modules.Except( offline.Modules ).Order( StringComparer.Ordinal ) );
        Assert.Contains( "BookProof.Module.References", offline.Modules );
        Assert.Contains( "References/ReferenceDialogs.cs", full.Files.Intersect( offline.Files ) );
        Assert.Contains( "References/ZoteroDialogs.cs", full.Files.Except( offline.Files ) );
        Assert.DoesNotContain( offline.Files, path => path.Contains( "Zotero", StringComparison.Ordinal ) );
        Assert.DoesNotContain( full.Files.Union( offline.Files ), path => IsReferenceDialog( path )
            || path is "References/ReferenceProviders.cs" or "References/ZoteroModule.cs" or "References/ReferencesModule.cs" );
        Assert.True( File.Exists( Repository.Source( "References", "Dialogs/Library/ReferenceImportDialog.cs" ) ) );
        Assert.True( File.Exists( Repository.Source( "References", "ReferencesModule.cs" ) ) );
        Assert.True( File.Exists( Repository.Source( "Zotero", "Dialogs/ZoteroLibraryDialog.cs" ) ) );
        Assert.True( File.Exists( Repository.Source( "Zotero", "ZoteroModule.cs" ) ) );
    }

    // #647 and #659. A provider cannot re-enable a missing parent. The shared ribbon remains in its own package.
    [ Fact ]
    public async Task RemovingReferencesAlsoRemovesItsProvider()
    {
        var ( modules, files ) = await DesktopAsync( "-p:BookProofIncludeReferences=false", "-p:BookProofIncludeZotero=true" );
        Assert.Contains( "BookProof.Module.Core", modules );
        Assert.DoesNotContain( modules, module => module is "BookProof.Module.Zotero" or "BookProof.Module.Zotero.Desktop" or "BookProof.Module.References" );
        Assert.Contains( "BookProof.Module.Ribbon", modules );
        Assert.Contains( "Shell/Ribbon/RibbonHost.cs", files );
        Assert.DoesNotContain( "Shell/Ribbon/RibbonModule.cs", files );
        Assert.DoesNotContain( "Shell/Ribbon/ReferencesRibbon.cs", files );
        var ribbon = await ItemsAsync( "Ribbon", "Compile" );
        Assert.Contains( "RibbonModule.cs", Identities( ribbon, "Compile" ) );
        Assert.Contains( "ReferencesRibbon.cs", Identities( ribbon, "Compile" ) );
        Assert.Equal( [ "References/ReferenceCommands.cs" ], files.Where( path => path.StartsWith( "References/", StringComparison.Ordinal ) ) );
        Assert.DoesNotContain( files, path => IsReferenceDialog( path ) || path.StartsWith( "Studio/References/", StringComparison.Ordinal ) );
    }

    private static bool IsReferenceDialog( string path ) =>
        path.StartsWith( "Dialogs/References/", StringComparison.Ordinal ) || path.StartsWith( "Dialogs/Coordinates/", StringComparison.Ordinal );

    private static async Task<( HashSet<string> Modules, HashSet<string> Files )> DesktopAsync( params string[] properties )
    {
        var items = await ItemsAsync( "App", "Compile,AdditionalFiles,EmbeddedResource,BookProofModuleReference", properties );
        var files = new[] { "Compile", "AdditionalFiles", "EmbeddedResource" }.SelectMany( kind => Identities( items, kind ) );
        return ( Identities( items, "BookProofModuleReference" ).ToHashSet(), files.ToHashSet() );
    }

    private static IEnumerable<string> Identities( JsonElement items, string kind ) =>
        items.GetProperty( kind ).EnumerateArray().Select( item => item.GetProperty( "Identity" ).GetString()!.Replace( '\\', '/' ) );

    private static async Task<JsonElement> ItemsAsync( string project, string kinds, params string[] properties )
    {
        var output = await Repository.RunAsync( Repository.Root, 0, "dotnet",
            [ "msbuild", "src/BookProof." + project, "-nologo", "-getItem:" + kinds, .. properties ] );
        using var document = JsonDocument.Parse( output );
        return document.RootElement.GetProperty( "Items" ).Clone();
    }
}
