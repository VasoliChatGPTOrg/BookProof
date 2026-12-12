using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.References;

[ JsonSerializable( typeof( CitationLibrary ) ) ]
public sealed partial class ReferencePreferenceJson : JsonSerializerContext;

/// <summary>Owns the device library format and location within the settings directory. The host supplies its lock and atomic writer.</summary>
public sealed class ReferencePreferenceFile( string directory, Func<string, IDisposable> lockForUpdate,
    Action<string, CitationLibrary, JsonTypeInfo<CitationLibrary>> writeJson ) : ILocalReferenceStore
{
    private readonly string _path = Path.Combine( directory, "references.json" );

    public IDisposable LockForUpdate() => lockForUpdate( _path );

    public void Write( CitationLibrary library ) => writeJson( _path, library, ReferencePreferenceJson.Default.CitationLibrary );

    public CitationLibrary Read()
    {
        try
        {
            using var source = File.OpenRead( _path );
            return JsonSerializer.Deserialize( source, ReferencePreferenceJson.Default.CitationLibrary )
                ?? throw new InvalidDataException( ReferenceUiText.LocalReferenceLibraryInvalid );
        }
        catch ( Exception error ) when ( error is FileNotFoundException or DirectoryNotFoundException )
        {
            return new();
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ReferenceUiText.LocalReferenceLibraryInvalid, error );
        }
    }
}
