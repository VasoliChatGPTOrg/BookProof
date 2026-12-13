namespace Vipl.BookProof.Zotero;

/// <summary>What became of a key the API accepted.</summary>
public enum ZoteroWebKeyKept
{
    /// <summary>The key lasts until the application closes, as the reader chose or because the device has no store.</summary>
    ForSession,

    /// <summary>The key is in the platform's credential store, to be used again after a restart when the reader refreshes.</summary>
    OnDevice,

    /// <summary>The reader asked to remember the key, but the store refused; the key lasts for the session only.</summary>
    StoreRefused
}

/// <summary>
/// The reader's optional connection to the Zotero web API. Nothing connects until the reader enters a key and asks to
/// connect, or asks to refresh: not at startup and not on a workspace switch. A key the API accepted is kept in the
/// platform's credential store only when the reader asked to remember it on this device; otherwise it lasts for the
/// session. The preference file records only that choice, never the key, so startup reads neither the store nor the
/// network: a remembered key is read from the store and sent to the API first when the reader refreshes. A key the API
/// refuses is removed and not sent again. Disconnecting removes the stored key, the provider and what it read; records
/// already in a project stay there.
/// </summary>
public sealed class ZoteroWebConnection( ICredentialStore credentials, Func<bool> isKeyRemembered, Func<bool, bool> trySaveKeyPreference,
    Func<HttpMessageInvoker>? openTransport = null, ZoteroWebBackoff? backoff = null ) : IDisposable
{
    /// <summary>The identity of the key in the credential store; no other provider or account shares it.</summary>
    public static readonly CredentialIdentity KeyIdentity = new( "zotero-web-api", "api-key" );

    private readonly ZoteroTransport _transport = new( ZoteroSource.Web, openTransport );
    private ZoteroWebProvider? _provider;
    private bool _keyRetired;

    /// <summary>The libraries the API last listed, offered again while it cannot be asked.</summary>
    private ImmutableArray<ReferenceLibraryInfo> _libraries = [];

    /// <summary>What the API last said, or null while no key is in use.</summary>
    public ReferenceProviderStatus? Status { get; private set; }

    /// <summary>The user name of the key's owner; it is not a secret.</summary>
    public string? AccountName => _provider?.AccountName;

    /// <summary>Whether the reader chose to remember the key on this device and it has not been removed since.</summary>
    public bool KeyRemembered => !_keyRetired && isKeyRemembered();

    /// <summary>What became of the key the API accepted last.</summary>
    public ZoteroWebKeyKept KeyKept { get; private set; }

    /// <summary>Whether this device can remember a key, and if not, why; asking never reads a secret.</summary>
    public Task<CredentialStoreAvailability> StorageAsync( CancellationToken ct ) => credentials.AvailabilityAsync( ct );

    /// <summary>Reads the libraries and remembers what it read, so records read earlier stay searchable offline; null while disconnected.</summary>
    public ReferenceLibraryReader? Reader { get; private set; }

    /// <summary>Whether a key is in use or remembered on this device, so Refresh and Disconnect have something to act on.</summary>
    public bool HasKey => _provider is not null || KeyRemembered;

    /// <summary>
    /// Asks the API what <paramref name="apiKey"/> may read. Only a key it accepts replaces the connection in use; it is
    /// then kept in the credential store when <paramref name="remember"/> asks for it, and a key remembered earlier is
    /// removed when it does not. Any other answer leaves the connection, the store and the choice as they were.
    /// </summary>
    public async Task<ReferenceProviderStatus> ConnectAsync( string apiKey, bool remember, CancellationToken ct )
    {
        var provider = new ZoteroWebProvider( _transport.Current, apiKey, backoff );
        var status = ( await Task.Run( () => provider.CheckAsync( ct ), ct ) ).Status;
        if ( status != ReferenceProviderStatus.Connected )
            return status;
        KeyKept = remember ? await RememberAsync( apiKey, ct ) : await ForgetStoredKeyAsync() ? ZoteroWebKeyKept.ForSession : ZoteroWebKeyKept.StoreRefused;
        Adopt( provider );
        Status = status;
        return status;
    }

    /// <summary>
    /// Asks the API again what the key may read and lists its libraries. A key remembered in an earlier session is read
    /// from the store and sent only here, at the reader's request. Returns null when there is no key to refresh.
    /// </summary>
    /// <exception cref="CredentialStoreException">The store refused to give the remembered key.</exception>
    public async Task<ReferenceProviderStatus?> RefreshAsync( CancellationToken ct )
    {
        if ( _provider is null )
        {
            if ( !KeyRemembered )
                return null;
            // A native store can finish the read after cancellation, disconnect or a new connection.
            var stored = await credentials.ReadAsync( KeyIdentity, ct );
            ct.ThrowIfCancellationRequested();
            if ( _provider is not null || !KeyRemembered )
                return Status;
            if ( stored is null || !ZoteroWebProvider.IsWellFormedKey( stored ) )
            {
                // The key was removed from the store outside BookProof; the choice no longer has a key to use.
                trySaveKeyPreference( false );
                return null;
            }

            KeyKept = ZoteroWebKeyKept.OnDevice;
            Adopt( new ZoteroWebProvider( _transport.Current, stored, backoff ) );
        }

        var provider = _provider!;
        var status = ( await Task.Run( () => provider.CheckAsync( ct ), ct ) ).Status;
        if ( await RecordAsync( provider, status ) && status == ReferenceProviderStatus.Connected )
        {
            await ListAsync( provider, ct );
        }

        return Status;
    }

    /// <summary>The libraries the key may read, or those listed earlier when the API cannot be asked now.</summary>
    public async Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct )
    {
        if ( _provider is { } provider )
        {
            await ListAsync( provider, ct );
        }

        return _libraries;
    }

    /// <summary>
    /// Forgets the provider and what it read at once, then removes the stored key. Records and citations in a project are
    /// not touched. Returns false when the store refused to remove a remembered key, which is then never used again.
    /// </summary>
    public Task<bool> DisconnectAsync()
    {
        _provider = null;
        Reader = null;
        _libraries = [];
        Status = null;
        return ForgetStoredKeyAsync();
    }

    public void Dispose() => _transport.Dispose();

    private void Adopt( ZoteroWebProvider provider )
    {
        _provider = provider;
        Reader = new( provider );
        _libraries = [];
    }

    private async Task ListAsync( ZoteroWebProvider provider, CancellationToken ct )
    {
        try
        {
            var libraries = await Task.Run( () => provider.LibrariesAsync( ct ), ct );
            if ( await RecordAsync( provider, ReferenceProviderStatus.Connected ) )
            {
                _libraries = libraries;
            }
        }
        catch ( ReferenceProviderException error )
        {
            await RecordAsync( provider, error.Status );
        }
    }

    /// <summary>
    /// Keeps what the API said about <paramref name="provider"/> while it is still the one in use, which it is not after
    /// a disconnect or a new connection during the request; a refused key leaves the credential store at once.
    /// </summary>
    private async Task<bool> RecordAsync( ZoteroWebProvider provider, ReferenceProviderStatus status )
    {
        if ( !ReferenceEquals( provider, _provider ) )
            return false;
        Status = status;
        if ( status == ReferenceProviderStatus.Unauthorized )
        {
            await ForgetStoredKeyAsync();
        }

        return true;
    }

    /// <summary>
    /// Keeps <paramref name="apiKey"/> in the store and then records the choice, so the choice never names a key the store
    /// does not hold. A refusal of either leaves no remembered key, and the key lasts for the session.
    /// </summary>
    private async Task<ZoteroWebKeyKept> RememberAsync( string apiKey, CancellationToken ct )
    {
        try
        {
            await credentials.WriteAsync( KeyIdentity, apiKey, ct );
        }
        catch ( CredentialStoreException )
        {
            await ForgetStoredKeyAsync();
            return ZoteroWebKeyKept.StoreRefused;
        }

        if ( trySaveKeyPreference( true ) )
        {
            _keyRetired = false;
            return ZoteroWebKeyKept.OnDevice;
        }

        await DeleteStoredKeyAsync();
        return ZoteroWebKeyKept.StoreRefused;
    }

    /// <summary>
    /// Removes a remembered key from the store, then the choice that names it. The store is asked only when a key was
    /// remembered, so a session-only connection never touches it. Returns false when the store refused; the choice is
    /// cleared anyway, so the key left behind is never used.
    /// </summary>
    private Task<bool> ForgetStoredKeyAsync() => KeyRemembered ? DeleteStoredKeyAsync() : Task.FromResult( true );

    private async Task<bool> DeleteStoredKeyAsync()
    {
        // Revoke use synchronously, even if the platform is still deleting or refuses the request.
        _keyRetired = true;
        var removed = true;
        try
        {
            await credentials.DeleteAsync( KeyIdentity, CancellationToken.None );
        }
        catch ( CredentialStoreException )
        {
            removed = false;
        }

        if ( _keyRetired )
        {
            trySaveKeyPreference( false );
        }

        return removed;
    }
}
