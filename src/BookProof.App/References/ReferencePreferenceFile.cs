using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.App.References;

[ JsonSerializable( typeof( CitationLibrary ) ) ]
internal sealed partial class ReferencePreferenceJson : JsonSerializerContext;

internal sealed class ReferencePreferenceFile( StudioAppearance appearance ) : ILocalReferenceStore
{
    private readonly string _path = Path.Combine( Path.GetDirectoryName( appearance.SettingsPath )!, "references.json" );

    public IDisposable LockForUpdate() => PreferenceFile.LockForUpdate( _path );

    public void Write( CitationLibrary library ) => PreferenceFile.WriteJson( _path, library, ReferencePreferenceJson.Default.CitationLibrary );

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
