namespace Vipl.BookProof.References;

/// <summary>How a saved record compares with what its provider holds now.</summary>
public enum ReferenceMetadataStatus
{
    /// <summary>The provider has the record with the same metadata and version.</summary>
    Unchanged,

    /// <summary>The provider has the record with other metadata or another version.</summary>
    Changed,

    /// <summary>The provider's library was read completely and no longer has the record, for example because it was deleted there.</summary>
    Missing,

    /// <summary>The provider could not be read for this record's library; the saved snapshot is all that is known.</summary>
    Unavailable
}

/// <summary>
/// One saved record and what its provider holds: the current record when it was found, the metadata fields that differ, and why the
/// provider could not be read when it was unavailable.
/// </summary>
public sealed record ReferenceMetadataChange( BibliographicItem Saved, ReferenceMetadataStatus Status, BibliographicItem? Current = null,
    ImmutableArray<string> Fields = default, ReferenceProviderStatus? Failure = null );

/// <summary>
/// An explicit re-read of selected project records from their provider (#687, transferred from #394: "re-read selected provider metadata
/// only when explicitly requested, compare snapshots and show missing/deleted/changed entries ... handle partial provider failures without
/// stale destructive writes"). Reading changes nothing. Each selected record is compared with the provider's current record of its
/// library; a library that fails part of the way leaves its unread records unavailable while those already read are compared, and a
/// record is missing only when its library was read to the end. Applying replaces only changed snapshots, as one citation library change
/// against the library that was read; missing and unavailable records keep their snapshots, so offline citations still render.
/// </summary>
public sealed class ReferenceMetadataRefresh
{
    private ReferenceMetadataRefresh( CitationLibrary library, ImmutableArray<ReferenceMetadataChange> changes )
    {
        Library = library;
        Changes = changes;
    }

    /// <summary>The project library the records were read for; applying is refused once the project holds another.</summary>
    private CitationLibrary Library { get; }

    /// <summary>The selected records in library order with their comparison.</summary>
    public ImmutableArray<ReferenceMetadataChange> Changes { get; }

    public int Count( ReferenceMetadataStatus status ) => Changes.Count( change => change.Status == status );

    /// <summary>Reads the provider's current records of the selected keys' libraries, page by page, until each library's selected records are found.</summary>
    public static async Task<ReferenceMetadataRefresh> ReadAsync( CitationLibrary library, IEnumerable<BibliographicKey> selected, IReferenceProvider provider,
        CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( selected );
        ArgumentNullException.ThrowIfNull( provider );
        HashSet<BibliographicKey> chosen = [ .. selected ];
        BibliographicItem[] saved = [ .. library.Items.Where( item => chosen.Contains( item.Key ) ) ];
        Dictionary<BibliographicKey, BibliographicItem> found = [];
        Dictionary<string, ReferenceProviderStatus> failed = new( StringComparer.Ordinal );
        foreach ( var group in saved.GroupBy( item => item.Key.Library, StringComparer.Ordinal ) )
        {
            HashSet<BibliographicKey> wanted = [ .. group.Select( item => item.Key ) ];
            try
            {
                for ( var start = 0; wanted.Count > 0; )
                {
                    ct.ThrowIfCancellationRequested();
                    var page = await provider.ItemsAsync( new( group.Key, Start: start ), ct ).ConfigureAwait( false );
                    foreach ( var item in page.Items.Where( item => wanted.Remove( item.Key ) ) )
                    {
                        found[ item.Key ] = item;
                    }

                    start = page.Start + page.Items.Length + page.Skipped;
                    if ( page.Items.Length + page.Skipped == 0 || start >= page.Total )
                        break;
                }
            }
            catch ( ReferenceProviderException error )
            {
                ct.ThrowIfCancellationRequested();
                failed[ group.Key ] = error.Status;
            }
        }

        return new( library, [ .. saved.Select( item => Compare( item, found, failed ) ) ] );
    }

    /// <summary>The library with the changed snapshots replaced in place; every other record and every citation stays as it is.</summary>
    public CitationLibrary Apply()
    {
        var current = Changes
            .Where( change => change.Status == ReferenceMetadataStatus.Changed )
            .ToDictionary( change => change.Saved.Key, change => change.Current! );
        return current.Count == 0 ? Library : Library with
        {
            Items = [ .. Library.Items.Select( item => current.GetValueOrDefault( item.Key, item ) ) ]
        };
    }

    /// <summary>Commits the changed snapshots as one Undo step; a project whose citation library changed since the read is refused.</summary>
    public void Commit( EditingSession session )
    {
        ArgumentNullException.ThrowIfNull( session );
        session.ChangeCitations( Library, Apply() );
    }

    private static ReferenceMetadataChange Compare( BibliographicItem saved, Dictionary<BibliographicKey, BibliographicItem> found,
        Dictionary<string, ReferenceProviderStatus> failed )
    {
        if ( !found.TryGetValue( saved.Key, out var current ) )
        {
            return failed.TryGetValue( saved.Key.Library, out var failure )
                ? new( saved, ReferenceMetadataStatus.Unavailable, Failure: failure )
                : new( saved, ReferenceMetadataStatus.Missing );
        }

        // The provider does not know the details of a newer BookProof either; replacing the snapshot must not delete them.
        current = current with
        {
            Metadata = current.Metadata with
            {
                Unknown = saved.Metadata.Unknown
            }
        };
        ImmutableArray<string> fields = [ .. Differences( saved, current ) ];
        return new( saved, fields.IsEmpty ? ReferenceMetadataStatus.Unchanged : ReferenceMetadataStatus.Changed, current, fields );
    }

    /// <summary>The names of the snapshot fields that differ, in the order of the metadata record, and the version.</summary>
    private static IEnumerable<string> Differences( BibliographicItem saved, BibliographicItem current )
    {
        var ( before, after ) = ( saved.Metadata, current.Metadata );
        ( string Name, bool Same )[] fields =
        [
            ( nameof( BibliographicMetadata.Type ), before.Type == after.Type ),
            ( nameof( BibliographicMetadata.Title ), before.Title == after.Title ),
            ( nameof( BibliographicMetadata.Date ), before.Date == after.Date ),
            ( nameof( BibliographicMetadata.Edition ), before.Edition == after.Edition ),
            ( nameof( BibliographicMetadata.Doi ), before.Doi == after.Doi ),
            ( nameof( BibliographicMetadata.Isbn ), before.Isbn == after.Isbn ),
            ( nameof( BibliographicMetadata.Issn ), before.Issn == after.Issn ),
            ( nameof( BibliographicMetadata.Language ), before.Language == after.Language ),
            ( nameof( BibliographicMetadata.Container ), before.Container == after.Container ),
            .. BibliographicMetadata.Publication.Select( field => ( field.Name, field.Read( before ) == field.Read( after ) ) ),
            ( nameof( BibliographicMetadata.Creators ), before.Creators.SequenceEqual( after.Creators ) ),
            ( nameof( BibliographicItem.Version ), saved.Version == current.Version )
        ];
        return fields.Where( field => !field.Same ).Select( field => field.Name );
    }
}
