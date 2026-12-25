using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // Issue #673: "roll back compatible modules without silently downgrading project data". A newer build may add a color, a kind or a member to
    // the notes of a reader. The older build after a rollback leaves such an entry out, as #498 states, and before this check its next save
    // deleted the note. The entry must come back unchanged after repeated saves, beside the reader's own later edits, and must not be repeated.
    [ Fact( DisplayName = "Notes, bookmarks and proofing decisions of a newer BookProof return unchanged after an older one edits and saves the project" ) ]
    public async Task NewerReaderEntriesSurviveOlderBuild()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await Html( "<p>First mark</p>" );
        var document = book.Documents.Single();
        var excerpt = document.Serialize()[ .. 4 ];
        ReadingAnnotation note = new( "known", AnnotationKind.Note, ReadingAnnotations.Colors[ 0 ], BookSide.Revision, document.Path, 0, excerpt.Length, excerpt, "Mine" );
        var project = new ReviewProject
        {
            After = book,
            Workspace =
            {
                Annotations = [ note ]
            }
        };
        Dictionary<string, JsonNode> newer = new()
        {
            [ "Annotations" ] = Annotation( "color", entry => entry[ "Color" ] = "Ultraviolet" ),
            [ "Bookmarks" ] = JsonNode.Parse( """{"Id":"newer","Side":1,"Path":"a.xhtml","Offset":0,"Length":4,"Label":"L","Excerpt":"text","Folder":"Thesis čćж"}""" )!,
            [ "ProofingExclusions" ] = JsonNode.Parse( """{"Path":"a.xhtml","Start":0,"Length":4,"Fingerprint":"longer than this version knows"}""" )!
        };
        var member = Annotation( "member", entry => entry[ "Reply" ] = new JsonArray( "Yes", 1.50 ) );
        await WithTemporaryProjectAsync( async path =>
        {
            await project.SaveAsync( path, token );
            await RewriteWorkspace( path,
                workspace =>
            {
                foreach ( var ( name, entry ) in newer )
                {
                    workspace[ name ]!.AsArray().Add( entry.DeepClone() );
                }

                workspace[ "Annotations" ]!.AsArray().Add( member.DeepClone() );
                // The same note twice is a repetition that this version can read, not something it does not know.
                workspace[ "Annotations" ]!.AsArray().Add( workspace[ "Annotations" ]![ 0 ]!.DeepClone() );
            } );

            for ( var pass = 0; pass < 2; pass ++ )
            {
                var older = await LoadCompatibleProjectAsync( path );
                Assert.Equal( "known", Assert.Single( older.Workspace.Annotations ).Id );
                older.Workspace.Annotations = [ older.Workspace.Annotations[ 0 ] with
                {
                    Note = "Edited " + pass
                } ];
                await older.SaveAsync( path, token );
            }

            await using var archive = await ZipFile.OpenReadAsync( path, token );
            using var manifest = JsonDocument.Parse( await ReadEntryAsync( archive, "project.json" ) );
            var saved = manifest.RootElement.GetProperty( "Workspace" );
            Assert.Equal( [ "known", "color", "member" ], saved.GetProperty( "Annotations" ).EnumerateArray().Select( entry => entry.GetProperty( "Id" ).GetString() ) );
            Assert.Equal( "Edited 1", saved.GetProperty( "Annotations" )[ 0 ].GetProperty( "Note" ).GetString() );
            Assert.True( JsonNode.DeepEquals( member, JsonNode.Parse( saved.GetProperty( "Annotations" )[ 2 ].GetRawText() ) ) );
            Assert.All( newer,
                entry => Assert.Single( saved.GetProperty( entry.Key ).EnumerateArray(), item => JsonNode.DeepEquals( entry.Value, JsonNode.Parse( item.GetRawText() ) ) ) );
        } );
        return;

        JsonObject Annotation( string id, Action<JsonObject> change )
        {
            var entry = JsonSerializer.SerializeToNode( note with
            {
                Id = id
            }, ReviewProject.JsonOptions.GetTypeInfo<ReadingAnnotation>() )!.AsObject();
            change( entry );
            return entry;
        }
    }
}
