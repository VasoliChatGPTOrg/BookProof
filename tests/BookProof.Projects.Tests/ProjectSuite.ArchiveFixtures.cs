using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

// The archives that asynchronous scenarios build or damage on purpose: small EPUBs held in memory and saved projects whose
// manifest a test rewrites. Each awaits the asynchronous archive and entry streams, so no scenario blocks on archive I/O (#512).
public sealed partial class ProjectSuite
{
    // #650. Compare the original entry bytes independently of the project serializer.
    private static async Task<byte[]> ReadEntryAsync( ZipArchive archive, string name )
    {
        var token = TestContext.Current.CancellationToken;
        await using var stream = await archive.GetEntry( name )!.OpenAsync( cancellationToken: token );
        using var memory = new MemoryStream();
        await stream.CopyToAsync( memory, token );
        return memory.ToArray();
    }

    /// <summary>
    /// Rewrites the manifest of the project saved at <paramref name="path"/> as an older, newer or damaged file holds it and returns
    /// the bytes of the rewritten file: <paramref name="edit"/> changes its JSON, <paramref name="damage"/> then changes its text and
    /// <paramref name="changeEntries"/> then changes the other entries of the project archive.
    /// </summary>
    private static async Task<byte[]> RewriteProjectJson( string path, Action<JsonObject> edit, Func<string, string>? damage = null, Func<ZipArchive, Task>? changeEntries = null )
    {
        await using ( var zip = await ZipFile.OpenAsync( path, ZipArchiveMode.Update, cancellationToken: TestContext.Current.CancellationToken ) )
        {
            var manifest = zip.GetEntry( "project.json" )!;
            JsonObject node;
            await using ( var input = await manifest.OpenAsync( cancellationToken: TestContext.Current.CancellationToken ) )
            {
                node = ( await JsonNode.ParseAsync( input, cancellationToken: TestContext.Current.CancellationToken ) )!.AsObject();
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

        return await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
    }
}
