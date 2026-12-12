namespace Vipl.BookProof.Zotero;

/// <summary>The transport that supplies the records, independent of the interface language.</summary>
public enum ZoteroSource
{
    Desktop, Web
}

/// <summary>A library and the particular reader that listed it.</summary>
public sealed record ReferenceSourceLibrary( ReferenceLibraryReader Reader, ReferenceLibraryInfo Library, ZoteroSource Source );

/// <summary>
/// The reference providers a workspace reads: Zotero Desktop on this computer and the Zotero web API. Each source keeps
/// its own reader, so a page read from one is never shown as the other's. Both identify a record by Zotero's own
/// library and item key, so the same item read from either is one record in a project, and records of different
/// libraries never merge. Imported files enter a project through <see cref="ReferenceImport"/> under their own identity.
/// </summary>
public sealed class ReferenceProviders( ZoteroConnection desktop, ZoteroWebConnection web )
{
    public ZoteroConnection Desktop => desktop;

    public ZoteroWebConnection Web => web;

    /// <summary>Whether some source can be browsed: Zotero Desktop is connected, or a web key is in use.</summary>
    public bool AnyReadable => desktop.Connected || web.Reader is not null;

    /// <summary>
    /// The libraries of every connected source, desktop first. A source that cannot be asked now offers those it listed
    /// earlier; one that never listed any offers none.
    /// </summary>
    public async Task<ImmutableArray<ReferenceSourceLibrary>> LibrariesAsync( CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var desktopReader = desktop.Connected ? desktop.Reader : null;
        ImmutableArray<ReferenceLibraryInfo> local = desktopReader is null ? [] : await desktop.LibrariesAsync( ct );
        var webReader = web.Reader;
        ImmutableArray<ReferenceLibraryInfo> remote = webReader is null ? [] : await web.LibrariesAsync( ct );
        ct.ThrowIfCancellationRequested();

        // A disconnect or a different web account can supersede either source while the other request runs.
        var libraries = ImmutableArray.CreateBuilder<ReferenceSourceLibrary>();
        if ( desktopReader is not null && desktop.Connected )
        {
            libraries.AddRange( local.Select( library => new ReferenceSourceLibrary( desktopReader, library, ZoteroSource.Desktop ) ) );
        }
        if ( webReader is not null && ReferenceEquals( webReader, web.Reader ) )
        {
            libraries.AddRange( remote.Select( library => new ReferenceSourceLibrary( webReader, library, ZoteroSource.Web ) ) );
        }
        return libraries.ToImmutable();
    }
}
