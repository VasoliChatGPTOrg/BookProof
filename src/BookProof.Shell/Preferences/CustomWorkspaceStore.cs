using System.Collections.Immutable;
using System.Text.Json;
using Vipl.BookProof.Core;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// The person's custom workspaces, kept beside the other preferences so every project can open them. A missing or
/// damaged file reads as no workspaces and never prevents startup; a failed write leaves the previous file in place.
/// </summary>
public sealed class CustomWorkspaceStore( string settingsPath )
{
    private static readonly Lock Gate = new();
    private static readonly JsonSerializerOptions ReadOptions = SavedEntries.ForEntries<CustomWorkspace>( LayoutPreferenceJson.Default.Options );

    public ImmutableArray<CustomWorkspace> Read()
    {
        lock ( Gate )
        {
            try
            {
                return File.Exists( settingsPath ) ? CustomWorkspaces.Normalize( JsonSerializer.Deserialize( File.ReadAllText( settingsPath ), ReadOptions.GetTypeInfo<CustomWorkspace[]>() ) ) : [];
            }
            catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException )
            {
                return [];
            }
        }
    }

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    public bool Write( ImmutableArray<CustomWorkspace> workspaces )
    {
        lock ( Gate )
        {
            try
            {
                PreferenceFile.WriteJson( settingsPath, workspaces.ToArray(), LayoutPreferenceJson.Default.CustomWorkspaceArray );
                return true;
            }
            catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
            {
                return false;
            }
        }
    }
}
