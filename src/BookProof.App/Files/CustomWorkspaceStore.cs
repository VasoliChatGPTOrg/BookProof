using System.Text.Json;

namespace Vipl.BookProof.App.Files;

/// <summary>
/// The person's custom workspaces, kept beside the other preferences so every project can open them. A missing or
/// damaged file reads as no workspaces and never prevents startup; a failed write leaves the previous file in place.
/// </summary>
internal sealed class CustomWorkspaceStore( string settingsPath )
{
    private static readonly object Gate = new();

    internal ImmutableArray<CustomWorkspace> Read()
    {
        lock ( Gate )
        {
            try
            {
                return File.Exists( settingsPath ) ? CustomWorkspaces.Normalize( JsonSerializer.Deserialize<CustomWorkspace[]>( File.ReadAllText( settingsPath ), SavedEntries.ForEntries<CustomWorkspace>() ) ) : [];
            }
            catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException )
            {
                return [];
            }
        }
    }

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    internal bool Write( ImmutableArray<CustomWorkspace> workspaces )
    {
        lock ( Gate )
        {
            try
            {
                PreferenceFile.WriteJson( settingsPath, workspaces.ToArray() );
                return true;
            }
            catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
            {
                return false;
            }
        }
    }
}
