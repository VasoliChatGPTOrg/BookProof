using System.Text.Json;

namespace Vipl.BookProof.App.Infrastructure;

/// <summary>
/// Reads and atomically replaces one enum preference saved as JSON. A missing, unreadable or unknown value reads as
/// the caller's fallback, so a damaged settings file never prevents startup.
/// </summary>
internal static class PreferenceFile
{
    internal static TPreference Read<TPreference>( string path, TPreference fallback ) where TPreference : struct, Enum
    {
        try
        {
            if ( !File.Exists( path ) )
                return fallback;
            var preference = JsonSerializer.Deserialize<TPreference>( File.ReadAllText( path ) );
            return Enum.IsDefined( preference ) ? preference : fallback;
        }
        catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException )
        {
            return fallback;
        }
    }

    internal static void Write<TPreference>( string path, TPreference preference ) where TPreference : struct, Enum
    {
        Validate( preference );
        WriteJson( path, preference );
    }

    internal static FileStream LockForUpdate( string path )
    {
        Directory.CreateDirectory( Path.GetDirectoryName( path )! );
        return new FileStream( path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None );
    }

    internal static void WriteJson<T>( string path, T value )
    {
        Directory.CreateDirectory( Path.GetDirectoryName( path )! );
        var temporary = path + "." + Guid.NewGuid().ToString( "N" ) + ".tmp";
        try
        {
            File.WriteAllText( temporary, JsonSerializer.Serialize( value ) );
            File.Move( temporary, path, true );
        }
        finally
        {
            if ( File.Exists( temporary ) )
            {
                File.Delete( temporary );
            }
        }
    }

    internal static void Validate<TPreference>( TPreference preference ) where TPreference : struct, Enum
    {
        if ( !Enum.IsDefined( preference ) )
        {
            throw new ArgumentOutOfRangeException( nameof( preference ) );
        }
    }
}
