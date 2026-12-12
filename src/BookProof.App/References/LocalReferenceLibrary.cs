using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.App.References;

[ JsonSerializable( typeof( CitationLibrary ) ) ]
internal sealed partial class ReferencePreferenceJson : JsonSerializerContext;

internal sealed class LocalReferenceLibrary( string path )
{
    internal Task<CitationLibrary> ReadAsync( CancellationToken ct ) => Task.Run( Read, ct );

    internal Task ReplaceAsync( CitationLibrary expected, CitationLibrary updated, CancellationToken ct ) => Task.Run( () =>
    {
        updated.Validate();
        ct.ThrowIfCancellationRequested();
        using var edit = PreferenceFile.LockForUpdate( path );
        if ( !Read().HasSameContent( expected ) )
        {
            throw new InvalidDataException( ReferenceUiText.LocalReferenceLibraryChanged );
        }

        ct.ThrowIfCancellationRequested();
        PreferenceFile.WriteJson( path, updated, ReferencePreferenceJson.Default.CitationLibrary );
    },
        ct );

    private CitationLibrary Read()
    {
        try
        {
            using var source = File.OpenRead( path );
            var library = JsonSerializer.Deserialize( source, ReferencePreferenceJson.Default.CitationLibrary );
            if ( library is null || !library.Occurrences.IsDefaultOrEmpty || library.Style is not null )
            {
                throw new InvalidDataException( ReferenceUiText.LocalReferenceLibraryInvalid );
            }
            library.Validate();
            return library;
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
