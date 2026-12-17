using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>The device owns the settings path, cross-process lock and atomic file replacement.</summary>
public interface ILocalReferenceStore
{
    CitationLibrary Read();

    IDisposable LockForUpdate();

    void Write( CitationLibrary library );
}

/// <summary>Imports records into the local library only while its preview is still current.</summary>
public sealed class LocalReferenceLibrary( ILocalReferenceStore store )
{
    public Task<CitationLibrary> ReadAsync( CancellationToken ct ) => Task.Run( () => Read( ct ), ct );

    public Task<bool> TryReplaceAsync( CitationLibrary expected, CitationLibrary updated, CancellationToken ct ) => Task.Run( () =>
    {
        Validate( updated );
        ct.ThrowIfCancellationRequested();
        using var edit = store.LockForUpdate();
        if ( !Read( ct ).HasSameContent( expected ) )
            return false;

        ct.ThrowIfCancellationRequested();
        store.Write( updated );
        return true;
    },
        ct );

    private CitationLibrary Read( CancellationToken ct )
    {
        var library = store.Read();
        ct.ThrowIfCancellationRequested();
        Validate( library );
        return library;
    }

    private static void Validate( CitationLibrary library )
    {
        if ( !library.Occurrences.IsDefaultOrEmpty || library.Style is not null || library.Bibliography is not null )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidCitationLibrary );
        }
        library.Validate();
    }
}
