namespace Vipl.BookProof.Zotero.Presentation;

/// <summary>Receives the connection dialogs and the workspace lifetime for one host.</summary>
public sealed record ZoteroConnectionHost(
    Func<Task<bool?>> Desktop,
    Func<CredentialStoreAvailability, Task<bool>> Web,
    Func<bool> Closed,
    Action Changed,
    Action<string> Report );

/// <summary>Coordinates provider state, device storage and the lifetime of refresh requests for one workspace.</summary>
public sealed class ZoteroConnectionWorkflow( ReferenceProviders providers, ZoteroConnectionHost host, bool isBrowser ) : IDisposable
{
    public ZoteroCommandState State { get; } = new( providers, isBrowser );

    public void Register( RegisterReferenceCommand register, Func<string?> revisionUnavailable, Func<Task> browse, Func<Task> updateRecords ) =>
        State.Register( register, revisionUnavailable,
            new( browse, updateRecords, ConnectZoteroAsync, ConnectZoteroWebAsync, RefreshZoteroWebAsync, DisconnectZoteroWebAsync ) );

    public void Dispose() => _zoteroWebWork.Dispose();

    /// <summary>
    /// Shows the state of Zotero Desktop and saves the reader's choice to connect or disconnect. Nothing in the project
    /// changes: a connection only allows later commands to read the library, and disconnecting keeps saved citations.
    /// </summary>
    private async Task ConnectZoteroAsync()
    {
        if ( await host.Desktop() is not { } connect || host.Closed() )
            return;
        providers.Desktop.Remember( connect );
        host.Changed();
        host.Report( connect ? ZoteroUiText.ZoteroConnected : ZoteroUiText.ZoteroDisconnected );
    }

    /// <summary>The background work of the web API commands; closing the window or a newer request cancels it.</summary>
    // Session: kept, the Zotero web connection belongs to the application, not to a session.
    private readonly LatestOperation _zoteroWebWork = new();

    private ZoteroWebConnection ZoteroWeb => providers.Web;

    /// <summary>
    /// Asks for a web API key and connects once the API accepted it, keeping the key on this device only when the reader
    /// asked and the device can. Nothing in the project changes, and the key appears in no message: the status line names
    /// the account and, unless the key lasts for the session as chosen, where it is kept.
    /// </summary>
    private async Task ConnectZoteroWebAsync()
    {
        var web = ZoteroWeb;
        var storage = await web.StorageAsync( CancellationToken.None );
        if ( host.Closed() || !await host.Web( storage ) || host.Closed() )
            return;
        host.Changed();
        var connected = State.WebDescription;
        host.Report( State.StorageNotice is { } notice ? ControlsText.Format( ControlsText.TwoPartDetail, connected, notice ) : connected );
    }

    /// <summary>
    /// Asks the API again what the key may read and reports its true state; records read earlier stay available. A key
    /// remembered on this device is read from the credential store here, and a refusal of the store is reported.
    /// </summary>
    private Task RefreshZoteroWebAsync() => _zoteroWebWork.RunAsync( async work =>
    {
        var web = ZoteroWeb;
        ReferenceProviderStatus? status;
        try
        {
            status = await web.RefreshAsync( work.Token );
        }
        catch ( CredentialStoreException )
        {
            if ( work.IsCurrent && !host.Closed() )
            {
                host.Report( ZoteroUiText.ZoteroWebKeyUnreadable );
            }

            return;
        }

        if ( !work.IsCurrent || host.Closed() )
            return;
        host.Changed();
        host.Report( status is { } answer ? ZoteroUiText.DescribeWebStatus( answer, web.AccountName ) : ZoteroUiText.ZoteroWebNoStoredKey );
    } );

    /// <summary>
    /// Removes the connection state at once and the stored key after it; records and citations already in the project
    /// stay. A key the credential store refused to remove is named, so the reader can remove it there.
    /// </summary>
    private async Task DisconnectZoteroWebAsync()
    {
        _zoteroWebWork.Cancel();
        var removal = ZoteroWeb.DisconnectAsync();
        host.Changed();
        host.Report( ZoteroUiText.ZoteroWebDisconnected );
        if ( await removal || host.Closed() )
            return;
        host.Report( ControlsText.Format( ZoteroUiText.ZoteroWebKeyNotRemoved, ZoteroWebConnection.KeyIdentity.QualifiedName ) );
    }
}
