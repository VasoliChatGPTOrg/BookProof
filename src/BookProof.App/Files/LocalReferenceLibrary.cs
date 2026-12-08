using System.Text.Json;

namespace Vipl.BookProof.App.Files;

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
            throw new InvalidDataException( UiText.LocalReferenceLibraryChanged );
        }

        ct.ThrowIfCancellationRequested();
        PreferenceFile.WriteJson( path, updated, PreferenceJson.Default.CitationLibrary );
    },
        ct );

    private CitationLibrary Read()
    {
        try
        {
            using var source = File.OpenRead( path );
            var library = JsonSerializer.Deserialize( source, PreferenceJson.Default.CitationLibrary );
            if ( library is null || !library.Occurrences.IsDefaultOrEmpty || library.Style is not null )
            {
                throw new InvalidDataException( UiText.LocalReferenceLibraryInvalid );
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
            throw new InvalidDataException( UiText.LocalReferenceLibraryInvalid, error );
        }
    }
}
