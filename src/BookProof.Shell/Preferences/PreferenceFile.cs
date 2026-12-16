using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// The file operations preference stores share: an atomic JSON replacement, the cross-process edit lock and the check
/// that an enum choice is a defined member. <see cref="PreferenceStore{T}"/> owns reading and holding a preference.
/// </summary>
public static class PreferenceFile
{
    public static FileStream LockForUpdate( string path )
    {
        Directory.CreateDirectory( Path.GetDirectoryName( path )! );
        return new FileStream( path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None );
    }

    public static void WriteJson<T>( string path, T value, JsonTypeInfo<T> typeInfo )
    {
        Directory.CreateDirectory( Path.GetDirectoryName( path )! );
        var temporary = path + "." + Guid.NewGuid().ToString( "N" ) + ".tmp";
        try
        {
            File.WriteAllText( temporary, JsonSerializer.Serialize( value, typeInfo ) );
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

    public static void Validate<TPreference>( TPreference preference ) where TPreference : struct, Enum
    {
        if ( !Enum.IsDefined( preference ) )
        {
            throw new ArgumentOutOfRangeException( nameof( preference ) );
        }
    }
}
