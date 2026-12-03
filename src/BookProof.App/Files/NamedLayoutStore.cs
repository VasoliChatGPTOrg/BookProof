using System.Text.Json;

namespace Vipl.BookProof.App.Files;

/// <summary>
/// The person's saved workspace layouts, kept beside the other preferences so every project can use them. A missing or
/// damaged file reads as no layouts and never prevents startup; a failed write leaves the previous file in place.
/// </summary>
internal sealed class NamedLayoutStore( string settingsPath )
{
    private static readonly object Gate = new();

    internal ImmutableArray<NamedWorkspaceLayout> Read( IEnumerable<string> reserved )
    {
        lock ( Gate )
        {
            try
            {
                if ( !File.Exists( settingsPath ) )
                    return [];
                return NamedLayouts.Normalize( JsonSerializer.Deserialize<NamedWorkspaceLayout?[]>( File.ReadAllText( settingsPath ) ), reserved );
            }
            catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException )
            {
                return [];
            }
        }
    }

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    internal bool Write( IReadOnlyList<NamedWorkspaceLayout> layouts )
    {
        lock ( Gate )
        {
            try
            {
                PreferenceFile.WriteJson( settingsPath, layouts.ToArray() );
                return true;
            }
            catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
            {
                return false;
            }
        }
    }
}
