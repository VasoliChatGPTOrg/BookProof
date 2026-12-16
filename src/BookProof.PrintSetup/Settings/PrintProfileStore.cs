using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.PrintSetup;

[ JsonSerializable( typeof( string[] ) ) ]
internal sealed partial class PrintPreferenceJson : JsonSerializerContext;

/// <summary>
/// The person's kept print profiles, stored beside the other preferences as the same profile files that are exported,
/// so every project can start from them. A missing or damaged file reads as no profiles, a single damaged profile is
/// left out, and neither prevents startup; a failed write leaves the previous file in place.
/// </summary>
public sealed class PrintProfileStore( string settingsPath )
{
    public const string SettingsFileName = "print-profiles.json";

    private static readonly Lock Gate = new();

    public ImmutableArray<PrintProfile> Read()
    {
        lock ( Gate )
        {
            try
            {
                return File.Exists( settingsPath )
                    ? [ .. ( JsonSerializer.Deserialize( File.ReadAllText( settingsPath ), PrintPreferenceJson.Default.StringArray ) ?? [] ).Select( Readable ).OfType<PrintProfile>().Take( PrintProfileLibrary.MaximumCount ) ]
                    : [];
            }
            catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException )
            {
                return [];
            }
        }
    }

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    public bool Write( ImmutableArray<PrintProfile> profiles )
    {
        lock ( Gate )
        {
            try
            {
                PreferenceFile.WriteJson( settingsPath, profiles.Select( PrintProfileFile.Serialize ).ToArray(), PrintPreferenceJson.Default.StringArray );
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
