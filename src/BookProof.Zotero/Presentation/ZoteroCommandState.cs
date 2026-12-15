namespace Vipl.BookProof.Zotero.Presentation;

public sealed record ZoteroActions( Func<Task> Browse, Func<Task> Connect, Func<Task> WebConnect, Func<Task> WebRefresh, Func<Task> WebDisconnect );

/// <summary>
/// Supplies live provider availability and localized explanations to a command router.
/// Reading the command state never opens a transport or asks the credential store for a key.
/// </summary>
public sealed class ZoteroCommandState( ReferenceProviders providers, bool isBrowser )
{
    private const string Library = "citation-library";
    private const string Desktop = "zotero-connect";
    public const string ConnectWeb = "zotero-web-connect";
    private const string RefreshWeb = "zotero-web-refresh";
    private const string DisconnectWeb = "zotero-web-disconnect";

    /// <summary>Bind the provider only when installed. Browsing needs a readable library before it can import into a revision.</summary>
    public void Register( RegisterReferenceCommand register, Func<string?> revisionUnavailable, ZoteroActions actions )
    {
        register( Library, actions.Browse, () => LibraryUnavailable() ?? revisionUnavailable() );
        register( Desktop, actions.Connect, DesktopUnavailable );
        register( ConnectWeb, actions.WebConnect, WebConnectUnavailable );
        register( RefreshWeb, actions.WebRefresh, WebRefreshUnavailable );
        register( DisconnectWeb, actions.WebDisconnect, WebDisconnectUnavailable );
    }

    private ZoteroWebConnection Web => providers.Web;

    public string? DesktopUnavailable() => isBrowser ? ZoteroUiText.ZoteroDesktopOnly : null;

    public string? LibraryUnavailable() => DesktopUnavailable() ?? ( providers.AnyReadable ? null : ZoteroUiText.ZoteroConnectFirst );

    public string? WebConnectUnavailable()
    {
        if ( isBrowser )
            return ZoteroUiText.ZoteroWebDesktopOnly;
        return Web.Status == ReferenceProviderStatus.Connected ? WebDescription : null;
    }

    /// <summary>A refused key may still be disconnected or replaced.</summary>
    public string? WebRefreshUnavailable() => WebDisconnectUnavailable()
        ?? ( Web.Status == ReferenceProviderStatus.Unauthorized ? ZoteroUiText.ZoteroWebStatusRefused : null );

    public string? WebDisconnectUnavailable()
    {
        if ( isBrowser )
            return ZoteroUiText.ZoteroWebDesktopOnly;
        return Web.HasKey ? null : ZoteroUiText.ZoteroWebConnectFirst;
    }

    public string WebDescription => Web.Status is { } status ? ZoteroUiText.DescribeWebStatus( status, Web.AccountName )
        : Web.KeyRemembered ? ZoteroUiText.ZoteroWebKeyRemembered : ZoteroUiText.ZoteroWebNotConnected;

    public string? StorageNotice => Web.Status == ReferenceProviderStatus.Connected ? Web.KeyKept switch
    {
        ZoteroWebKeyKept.OnDevice => ZoteroUiText.ZoteroWebKeyKeptOnDevice,
        ZoteroWebKeyKept.StoreRefused => ZoteroUiText.ZoteroWebKeyStoreRefused,
        _ => null
    } : null;
}
