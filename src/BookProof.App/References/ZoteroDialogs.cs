using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.References;

internal interface IZoteroDialogs
{
    Task<bool?> DesktopAsync( Window owner );

    Task<bool> WebAsync( Window owner, CredentialStoreAvailability storage );

    Task<BibliographicItem[]?> BrowseAsync( Window owner, ImmutableArray<ReferenceSourceLibrary> libraries, CitationLibrary project );
}

/// <summary>Native dialogs for one workspace's optional Zotero sources. Closing a dialog releases its pending requests.</summary>
internal sealed class ZoteroDialogs( ReferenceProviders providers ) : IZoteroDialogs
{
    public async Task<bool?> DesktopAsync( Window owner )
    {
        using var dialog = new ZoteroConnectionDialog( providers.Desktop.Connected, providers.Desktop.CheckAsync );
        return await dialog.ShowDialog<bool?>( owner );
    }

    public async Task<bool> WebAsync( Window owner, CredentialStoreAvailability storage )
    {
        using var dialog = new ZoteroWebConnectionDialog( storage, providers.Web.KeyRemembered, providers.Web.ConnectAsync );
        return await dialog.ShowDialog<bool?>( owner ) == true;
    }

    public async Task<BibliographicItem[]?> BrowseAsync( Window owner, ImmutableArray<ReferenceSourceLibrary> libraries, CitationLibrary project )
    {
        using var dialog = new ZoteroLibraryDialog( libraries, project.Items.Select( item => item.Key ).ToHashSet() );
        return await dialog.ShowDialog<BibliographicItem[]?>( owner );
    }
}
