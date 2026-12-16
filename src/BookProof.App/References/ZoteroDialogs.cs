using Microsoft.Extensions.DependencyInjection;
#if !SINGLE_VIEW
using Vipl.BookProof.Zotero.Desktop;
#endif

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
    internal static void Register( IServiceCollection services )
    {
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton<IZoteroDialogs, ZoteroDialogs>();
    }

    public async Task<bool?> DesktopAsync( Window owner )
    {
        return await DialogViewWindow.ShowAsync<bool?>( owner, new ZoteroConnectionDialog( UiText.ZoteroConnectionTitle, providers.Desktop.Connected, providers.Desktop.CheckAsync ) );
    }

    public async Task<bool> WebAsync( Window owner, CredentialStoreAvailability storage )
    {
        return await DialogViewWindow.ShowAsync<bool?>( owner, new ZoteroWebConnectionDialog( UiText.ZoteroWebConnectionTitle, storage, providers.Web.KeyRemembered, providers.Web.ConnectAsync ) ) == true;
    }

    public async Task<BibliographicItem[]?> BrowseAsync( Window owner, ImmutableArray<ReferenceSourceLibrary> libraries, CitationLibrary project )
    {
        return await DialogViewWindow.ShowAsync<BibliographicItem[]?>( owner, new ZoteroLibraryDialog( UiText.RibbonZoteroLibrary, libraries, project.Items.Select( item => item.Key ).ToHashSet() ) );
    }
}
