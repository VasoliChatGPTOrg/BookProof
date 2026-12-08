using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.App.Infrastructure;

/// <summary>
/// The file operations preference stores share: an atomic JSON replacement, the cross-process edit lock and the check
/// that an enum choice is a defined member. <see cref="PreferenceStore{T}"/> owns reading and holding a preference.
/// </summary>
internal static class PreferenceFile
{
    internal static FileStream LockForUpdate( string path )
    {
        Directory.CreateDirectory( Path.GetDirectoryName( path )! );
        return new FileStream( path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None );
    }

    internal static void WriteJson<T>( string path, T value, JsonTypeInfo<T> typeInfo )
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

    internal static void Validate<TPreference>( TPreference preference ) where TPreference : struct, Enum
    {
        if ( !Enum.IsDefined( preference ) )
        {
            throw new ArgumentOutOfRangeException( nameof( preference ) );
        }
    }
}

/// <summary>
/// Generated metadata for the preference files, with the default options they have always been written with. A store
/// reads with these options under the <see cref="SavedEntries"/> policy.
/// </summary>
[ JsonSerializable( typeof( InterfaceLanguage ) ) ]
[ JsonSerializable( typeof( AppearancePreference ) ) ]
[ JsonSerializable( typeof( ZoteroLink ) ) ]
[ JsonSerializable( typeof( ZoteroWebKeyStorage ) ) ]
[ JsonSerializable( typeof( ReadingPreferences ) ) ]
[ JsonSerializable( typeof( string[] ) ) ]
[ JsonSerializable( typeof( LexicalDictionarySource[] ) ) ]
[ JsonSerializable( typeof( RecentWorkspaceFile[] ) ) ]
[ JsonSerializable( typeof( NamedWorkspaceLayout[] ) ) ]
[ JsonSerializable( typeof( CustomWorkspace[] ) ) ]
[ JsonSerializable( typeof( ImmutableArray<ProofingTerm> ) ) ]
[ JsonSerializable( typeof( CitationLibrary ) ) ]
internal sealed partial class PreferenceJson : JsonSerializerContext;
