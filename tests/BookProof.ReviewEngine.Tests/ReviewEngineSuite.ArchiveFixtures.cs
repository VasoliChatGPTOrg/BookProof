using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    // #656. The comparison scenarios include restoring legacy archives and the review state.
    private static void UseLegacyManifest( JsonObject json )
    {
        json[ "Version" ] = 1;
        json.Remove( "Workspace" );
    }
    private static async Task<ReviewProject> LoadCompatibleProjectAsync( string path )
    {
        var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
        Assert.False( loaded.RequiresCompatibilityCopy );
        Assert.Empty( loaded.LoadWarnings );
        return loaded;
    }
    // #650, #667. Keep the saved project available during the assertions and clean it up on failure.
    private static Task WithReopenedProjectAsync( ReviewProject project, Action<ReviewProject> verify ) =>
        WithTemporaryProjectAsync( async path => verify( await ReopenAtAsync( project, path ) ) );

    // #650 and #667. Some scenarios must reload the same archive across several editions.
    private static async Task<ReviewProject> ReopenAtAsync( ReviewProject project, string path )
    {
        var token = TestContext.Current.CancellationToken;
        await project.SaveAsync( path, cancellationToken: token );
        return await ReviewProject.LoadAsync( path, cancellationToken: token );
    }
    // #667. Rebuild after each edit so no projection survives a revision change.
    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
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
