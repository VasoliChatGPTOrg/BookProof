namespace Vipl.BookProof.App.References;

/// <summary>A library of one connected source, with the reader that reads it and the source's name.</summary>
internal sealed record ReferenceSourceLibrary( ReferenceLibraryReader Reader, ReferenceLibraryInfo Library, string Source );

/// <summary>
/// The reference providers a workspace reads: Zotero Desktop on this computer and the Zotero web API. Each source keeps
/// its own reader, so a page read from one is never shown as the other's. Both identify a record by Zotero's own
/// library and item key, so the same item read from either is one record in a project, and records of different
/// libraries never merge. Imported files enter a project through <see cref="ReferenceImport"/> under their own identity.
/// </summary>
internal sealed class ReferenceProviders( ZoteroConnection desktop, ZoteroWebConnection web )
{
    internal ZoteroConnection Desktop => desktop;

    internal ZoteroWebConnection Web => web;

    /// <summary>Whether some source can be browsed: Zotero Desktop is connected, or a web key is in use.</summary>
    internal bool AnyReadable => desktop.Connected || web.Reader is not null;

    /// <summary>
    /// The libraries of every connected source, desktop first. A source that cannot be asked now offers those it listed
    /// earlier; one that never listed any offers none.
    /// </summary>
    internal async Task<ImmutableArray<ReferenceSourceLibrary>> LibrariesAsync( CancellationToken ct )
    {
        var libraries = ImmutableArray.CreateBuilder<ReferenceSourceLibrary>();
        if ( desktop.Connected )
        {
            var reader = desktop.Reader;
            libraries.AddRange( ( await desktop.LibrariesAsync( ct ).ConfigureAwait(false) ).Select( library => new ReferenceSourceLibrary( reader, library, UiText.ZoteroDesktopSource ) ) );
        }

        if ( web.Reader is { } webReader )
        {
            libraries.AddRange( ( await web.LibrariesAsync( ct ).ConfigureAwait(false) ).Select( library => new ReferenceSourceLibrary( webReader, library, UiText.ZoteroWebSource ) ) );
        }

        return libraries.ToImmutable();
    }
}
