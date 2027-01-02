namespace Vipl.BookProof.Zotero.Presentation;

public sealed record ZoteroActions( Func<Task> Browse, Func<Task> UpdateRecords, Func<Task> Connect, Func<Task> WebConnect, Func<Task> WebRefresh,
    Func<Task> WebDisconnect );

/// <summary>
/// Supplies live provider availability and localized explanations to a command router.
/// Reading the command state never opens a transport or asks the credential store for a key.
/// </summary>
public sealed class ZoteroCommandState( ReferenceProviders providers, bool isBrowser )
{
    public const string Library = "citation-library";
    public const string UpdateRecords = "zotero-update-records";
    public const string Desktop = "zotero-connect";
    public const string ConnectWeb = "zotero-web-connect";
    private const string RefreshWeb = "zotero-web-refresh";
    private const string DisconnectWeb = "zotero-web-disconnect";

    /// <summary>Bind the provider only when installed. Browsing and updating records need a readable library and a revision.</summary>
    public void Register( RegisterReferenceCommand register, Func<string?> revisionUnavailable, ZoteroActions actions )
    {
        register( Library, actions.Browse, () => LibraryUnavailable() ?? revisionUnavailable() );
        register( UpdateRecords, actions.UpdateRecords, () => LibraryUnavailable() ?? revisionUnavailable() );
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

    /// <summary>Whether Zotero Desktop is connected and, when it did not let its library be read the last time, why and what to do.</summary>
    public string DesktopDescription
    {
        get
        {
            if ( DesktopUnavailable() is { } reason )
                return reason;
            if ( !providers.Desktop.Connected )
                return ZoteroUiText.ZoteroDisconnected;
            if ( providers.Desktop.LastAnswer == ReferenceProviderStatus.Connected )
                return ZoteroUiText.ZoteroConnected;
            var ( status, instructions ) = ZoteroUiText.DescribeDesktopStatus( providers.Desktop.LastAnswer );
            return ControlsText.Format( ControlsText.TwoPartDetail, status, instructions );
        }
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
