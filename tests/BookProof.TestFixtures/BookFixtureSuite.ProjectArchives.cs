using System.IO.Compression;
using System.Text.Json.Nodes;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

// #650, #656, #667. Project persistence, review and style history use the same archive lifecycle.
public abstract partial class BookFixtureSuite
{
    // #13. Design and review must observe the same Unicode CSS and line endings.
    protected const string EditedStylesheet = "/* Č exact source */\r\np { color: #123456; font-size: 22px; -vendor-rule: retained; }\r\n";

    // #13. Each resource draft needs a fresh revision without an undo checkpoint.
    protected static async Task<( Book Book, EditingSession Session )> ResourceSessionAsync()
    {
        var book = await ResourceBook();
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        return ( book, session );
    }

    // #650. The first project format predates workspace state.
    protected static void UseLegacyManifest( JsonObject json )
    {
        json[ "Version" ] = 1;
        json.Remove( "Workspace" );
    }

    // #667. Both history budgets use three consecutive committed edits with distinct revision markers.
    protected static async Task<SourceBuffer> CommitThreeChanges( EditingSession session, string marker, CancellationToken token )
    {
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        for ( var round = 0; round < 3; round ++ )
        {
            session.UpdateDraft( buffer, buffer.Draft.Replace( "</body>", $"<p>{marker}{round}</p></body>" ) );
            await session.ApplyDraftsAsync( ct: token );
        }
        return buffer;
    }

    // #650, #667. Keep the saved project available during the assertions and clean it up on failure.
    protected static Task WithReopenedProjectAsync( ReviewProject project, Action<ReviewProject> verify, CancellationToken token ) =>
        WithTemporaryProjectAsync( async path => verify( await ReopenAtAsync( project, path, token ) ) );

    // #650 and #667. Some scenarios must reload the same archive across several editions.
    protected static async Task<ReviewProject> ReopenAtAsync( ReviewProject project, string path, CancellationToken token )
    {
        await project.SaveAsync( path, cancellationToken: token );
        return await ReviewProject.LoadAsync( path, cancellationToken: token );
    }

    /// <summary>
    /// Rewrites the manifest of the project saved at <paramref name="path"/> as an older, newer or damaged file holds it and returns
    /// the bytes of the rewritten file: <paramref name="edit"/> changes its JSON, <paramref name="damage"/> then changes its text and
    /// <paramref name="changeEntries"/> then changes the other entries of the project archive.
    /// </summary>
    protected static async Task<byte[]> RewriteProjectJson( string path, Action<JsonObject> edit, Func<string, string>? damage = null, Func<ZipArchive, Task>? changeEntries = null, CancellationToken token = default )
    {
        await using ( var zip = await ZipFile.OpenAsync( path, ZipArchiveMode.Update, cancellationToken: token ) )
        {
            var manifest = zip.GetEntry( "project.json" )!;
            JsonObject node;
            await using ( var input = await manifest.OpenAsync( cancellationToken: token ) )
            {
                node = ( await JsonNode.ParseAsync( input, cancellationToken: token ) )!.AsObject();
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

        return await File.ReadAllBytesAsync( path, cancellationToken: token );
    }
}
