using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vipl.BookProof.Projects;

public sealed partial class ReviewProject
{
    /// <summary>The workspace lists that hold the reader's own work, one saved entry for each mark, note, stroke or decision.</summary>
    private static readonly ImmutableArray<( string Name, Func<WorkspaceState, int> Count )> ReaderLists =
    [
        ( nameof( WorkspaceState.Bookmarks ), state => state.Bookmarks.Count ),
        ( nameof( WorkspaceState.Annotations ), state => state.Annotations.Length ),
        ( nameof( WorkspaceState.Ink ), state => state.Ink.Length ),
        ( nameof( WorkspaceState.ProofingIgnoreRules ), state => state.ProofingIgnoreRules.Count ),
        ( nameof( WorkspaceState.ProofingExclusions ), state => state.ProofingExclusions.Count ),
        ( nameof( WorkspaceState.DisabledProofingRules ), state => state.DisabledProofingRules.Count )
    ];

    /// <summary>
    /// The entries of those lists that this version could not read, as they were saved (#673). They are not shown and have no effect here, but a
    /// save writes them back, so opening a project in an older BookProof does not delete what a newer one put in it.
    /// </summary>
    private ImmutableDictionary<string, ImmutableArray<JsonElement>> _unreadEntries = ImmutableDictionary<string, ImmutableArray<JsonElement>>.Empty;

    /// <summary>Keeps the entries of the saved settings that the restored workspace does not hold because they cannot be read alone either.</summary>
    private void KeepUnreadEntries( JsonElement settings )
    {
        foreach ( var ( name, count ) in ReaderLists )
        {
            if ( !settings.TryGetProperty( name, out var list ) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == count( Workspace ) )
                continue;

            ImmutableArray<JsonElement> unread = [ .. list.EnumerateArray().Where( entry => entry.ValueKind == JsonValueKind.Object && !ReadsAlone( name, count, entry ) ) ];
            if ( !unread.IsEmpty )
            {
                _unreadEntries = _unreadEntries.SetItem( name, unread );
            }
        }
    }

    /// <summary>Whether a workspace with only this entry holds it. An entry left out as a repetition of another one reads alone and is not kept twice.</summary>
    private static bool ReadsAlone( string name, Func<WorkspaceState, int> count, JsonElement entry )
    {
        var alone = new JsonObject
        {
            [ name ] = new JsonArray( JsonNode.Parse( entry.GetRawText() ) )
        };
        var saved = alone.Deserialize( ProjectReadOptions.GetTypeInfo<WorkspaceState>() );
        return count( WorkspaceState.Restore( saved, null, null, false ) ) == 1;
    }

    /// <summary>The settings to save: the workspace and, after its own entries, the ones that this version could not read.</summary>
    private JsonElement WorkspaceSettings( WorkspaceState workspace )
    {
        var settings = JsonSerializer.SerializeToElement( workspace, ProjectJson.Default.WorkspaceState );
        if ( _unreadEntries.IsEmpty )
            return settings;

        var node = JsonObject.Create( settings )!;
        foreach ( var ( name, entries ) in _unreadEntries )
        {
            var list = node[ name ]!.AsArray();
            foreach ( var entry in entries )
            {
                list.Add( JsonNode.Parse( entry.GetRawText() ) );
            }
        }

        return JsonElement.Parse( node.ToJsonString() );
    }
}
