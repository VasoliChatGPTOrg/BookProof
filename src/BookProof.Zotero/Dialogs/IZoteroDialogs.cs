namespace Vipl.BookProof.Zotero;

/// <summary>The module selects its views and typed results. The host supplies localized command titles and platform services.</summary>
public interface IZoteroDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    string Title( string key );

    ReferenceProviders Providers { get; }

    Task<bool?> DesktopAsync( TOwner owner ) =>
        ShowAsync<bool?>( owner, new ZoteroConnectionDialog( Title( "ZoteroConnectionTitle" ), Providers.Desktop.Connected, Providers.Desktop.CheckAsync ) );

    async Task<bool> WebAsync( TOwner owner, CredentialStoreAvailability storage )
    {
        return await ShowAsync<bool?>( owner, new ZoteroWebConnectionDialog( Title( "ZoteroWebConnectionTitle" ), storage, Providers.Web.KeyRemembered, Providers.Web.ConnectAsync ) ) == true;
    }

    Task<BibliographicItem[]?> BrowseAsync( TOwner owner, ImmutableArray<ReferenceSourceLibrary> libraries, CitationLibrary project ) =>
        ShowAsync<BibliographicItem[]?>( owner, new ZoteroLibraryDialog( Title( "RibbonZoteroLibrary" ), libraries, project.Items.Select( item => item.Key ).ToHashSet() ) );

    async Task<bool> UpdateRecordsAsync( TOwner owner, ReferenceMetadataRefresh refresh ) =>
        await ShowAsync<bool?>( owner, new ZoteroMetadataDialog( Title( "ZoteroUpdateRecordsTitle" ), refresh ) ) == true;
}
