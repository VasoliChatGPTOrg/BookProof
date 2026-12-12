using System.Text.Json.Nodes;

namespace Vipl.BookProof.Tests;

// The archives that asynchronous scenarios build or damage on purpose: small EPUBs held in memory and saved projects whose
// manifest a test rewrites. Each awaits the asynchronous archive and entry streams, so no scenario blocks on archive I/O (#512).
internal sealed partial class CoreSuite
{
    /// <summary>
    /// The entries of an archive in their order, each with its name and content. Two exports of an unchanged book hold the same
    /// entries, while their bytes differ when a clock tick falls between them, because every entry carries the time it was written.
    /// </summary>
    private static async Task<( string Name, byte[] Content )[]> ArchiveEntries( byte[] archive )
    {
        await using var zip = await ZipArchive.CreateAsync( new MemoryStream( archive ), ZipArchiveMode.Read, false, null );
        var entries = new List<( string, byte[] )>();
        foreach ( var entry in zip.Entries )
        {
            await using var input = await entry.OpenAsync();
            using var content = new MemoryStream();
            await input.CopyToAsync( content );
            entries.Add( ( entry.FullName, content.ToArray() ) );
        }

        return [ .. entries ];
    }

    /// <summary>Whether two archives hold the same entries in the same order with the same contents.</summary>
    private static async Task<bool> SameArchiveEntries( byte[] first, byte[] second )
    {
        var ( before, after ) = ( await ArchiveEntries( first ), await ArchiveEntries( second ) );
        return before.Length == after.Length && before.Zip( after ).All( pair => pair.First.Name == pair.Second.Name && pair.First.Content.SequenceEqual( pair.Second.Content ) );
    }

    /// <summary>
    /// Rewrites the manifest of the project saved at <paramref name="path"/> as an older, newer or damaged file holds it and returns
    /// the bytes of the rewritten file: <paramref name="edit"/> changes its JSON, <paramref name="damage"/> then changes its text and
    /// <paramref name="changeEntries"/> then changes the other entries of the project archive.
    /// </summary>
    private static async Task<byte[]> RewriteProjectJson( string path, Action<JsonObject> edit, Func<string, string>? damage = null,
        Func<ZipArchive, Task>? changeEntries = null )
    {
        await using ( var zip = await ZipFile.OpenAsync( path, ZipArchiveMode.Update ) )
        {
            var manifest = zip.GetEntry( "project.json" )!;
            JsonObject node;
            await using ( var input = await manifest.OpenAsync() )
            {
                node = ( await JsonNode.ParseAsync( input ) )!.AsObject();
            }

            edit( node );
            var text = node.ToJsonString();
            manifest.Delete();
            await AddEntry( zip, "project.json", Encoding.UTF8.GetBytes( damage is null ? text : damage( text ) ) );
            if ( changeEntries is not null )
            {
                await changeEntries( zip );
            }
        }

        return await File.ReadAllBytesAsync( path );
    }
}
