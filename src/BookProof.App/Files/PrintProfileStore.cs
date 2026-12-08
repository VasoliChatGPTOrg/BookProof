using System.Text.Json;

namespace Vipl.BookProof.App.Files;

/// <summary>
/// The person's kept print profiles, stored beside the other preferences as the same profile files that are exported,
/// so every project can start from them. A missing or damaged file reads as no profiles, a single damaged profile is
/// left out, and neither prevents startup; a failed write leaves the previous file in place.
/// </summary>
internal sealed class PrintProfileStore( string settingsPath )
{
    internal const string SettingsFileName = "print-profiles.json";

    private static readonly Lock Gate = new();

    internal ImmutableArray<PrintProfile> Read()
    {
        lock ( Gate )
        {
            try
            {
                return File.Exists( settingsPath )
                    ? [ .. ( JsonSerializer.Deserialize( File.ReadAllText( settingsPath ), PreferenceJson.Default.StringArray ) ?? [] ).Select( Readable ).OfType<PrintProfile>().Take( PrintProfileLibrary.MaximumCount ) ]
                    : [];
            }
            catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException )
            {
                return [];
            }
        }
    }

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    internal bool Write( ImmutableArray<PrintProfile> profiles )
    {
        lock ( Gate )
        {
            try
            {
                PreferenceFile.WriteJson( settingsPath, profiles.Select( PrintProfileFile.Serialize ).ToArray(), PreferenceJson.Default.StringArray );
                return true;
            }
            catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
            {
                return false;
            }
        }
    }

    private static PrintProfile? Readable( string? file ) => PrintProfileFile.Restore( file );
}
