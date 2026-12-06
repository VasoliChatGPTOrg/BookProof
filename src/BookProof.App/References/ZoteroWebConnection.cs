namespace Vipl.BookProof.App.References;

/// <summary>
/// The reader's optional connection to the Zotero web API. Nothing connects until the reader enters a key and asks to
/// connect, or asks to refresh: not at startup and not on a workspace switch. The key goes only to the provider and to
/// the credential store, and only after the API accepted it; a key the API refuses is removed and not sent again.
/// Disconnecting removes the stored key, the provider and what it read; records already in a project stay there.
/// </summary>
internal sealed class ZoteroWebConnection( ICredentialStore credentials, Func<HttpMessageInvoker> openTransport, ZoteroWebBackoff? backoff = null ) : IDisposable
{
    /// <summary>The name of the key in the credential store.</summary>
    internal const string CredentialName = "BookProof/zotero-web-api-key";

    private HttpMessageInvoker? _transport;
    private ZoteroWebProvider? _provider;

    /// <summary>The libraries the API last listed, offered again while it cannot be asked.</summary>
    private ImmutableArray<ReferenceLibraryInfo> _libraries = [];

    /// <summary>
    /// A transport to the web API that follows no redirect, so the key header is never sent to another address, and
    /// keeps no cookies. The browser build has none: the connection is offered only in the desktop application.
    /// </summary>
    internal static HttpMessageInvoker WebTransport()
    {
        if ( OperatingSystem.IsBrowser() )
        {
            throw new PlatformNotSupportedException( UiText.ZoteroWebDesktopOnly );
        }

        return new( new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        } );
    }

    /// <summary>What the API last said, or null while no key is in use.</summary>
    internal ReferenceProviderStatus? Status { get; private set; }

    /// <summary>The user name of the key's owner; it is not a secret.</summary>
    internal string? AccountName => _provider?.AccountName;

    /// <summary>Whether a key can be kept after the application closes; otherwise it lasts for this session only.</summary>
    internal bool KeepsKeyAcrossSessions => credentials.Persistent;

    /// <summary>Reads the libraries and remembers what it read, so records read earlier stay searchable offline; null while disconnected.</summary>
    internal ReferenceLibraryReader? Reader { get; private set; }

    /// <summary>Whether a key is in use or may be in the credential store, so Refresh and Disconnect have something to act on.</summary>
    internal bool HasKey => _provider is not null || credentials.Persistent;

    /// <summary>
    /// Asks the API what <paramref name="apiKey"/> may read. Only a key it accepts replaces the connection in use and is
    /// stored; any other answer leaves the connection and the store as they were.
    /// </summary>
    internal async Task<ReferenceProviderStatus> ConnectAsync( string apiKey, CancellationToken ct )
    {
        var provider = new ZoteroWebProvider( _transport ??= openTransport(), apiKey, backoff );
        var status = ( await Task.Run( () => provider.CheckAsync( ct ), ct ).ConfigureAwait(false) ).Status;
        if ( status != ReferenceProviderStatus.Connected )
            return status;
        credentials.Write( CredentialName, apiKey );
        Adopt( provider );
        Status = status;
        return status;
    }

    /// <summary>
    /// Asks the API again what the key may read and lists its libraries; a key kept from an earlier session is used only
    /// here, at the reader's request. Returns null when there is no key to refresh.
    /// </summary>
    internal async Task<ReferenceProviderStatus?> RefreshAsync( CancellationToken ct )
    {
        if ( _provider is null )
        {
            if ( credentials.Read( CredentialName ) is not { } stored || !ZoteroWebProvider.IsWellFormedKey( stored ) )
                return null;
            Adopt( new ZoteroWebProvider( _transport ??= openTransport(), stored, backoff ) );
        }

        var provider = _provider!;
        var status = ( await Task.Run( () => provider.CheckAsync( ct ), ct ).ConfigureAwait(false) ).Status;
        Record( provider, status );
        if ( status == ReferenceProviderStatus.Connected )
        {
            await ListAsync( provider, ct ).ConfigureAwait(false);
        }

        return Status;
    }

    /// <summary>The libraries the key may read, or those listed earlier when the API cannot be asked now.</summary>
    internal async Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct )
    {
        if ( _provider is { } provider )
        {
            await ListAsync( provider, ct ).ConfigureAwait(false);
        }

        return _libraries;
    }

    /// <summary>Removes the stored key, the provider and what it read. Records and citations in a project are not touched.</summary>
    internal void Disconnect()
    {
        credentials.Delete( CredentialName );
        _provider = null;
        Reader = null;
        _libraries = [];
        Status = null;
    }

    public void Dispose() => _transport?.Dispose();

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
            var libraries = await Task.Run( () => provider.LibrariesAsync( ct ), ct ).ConfigureAwait(false);
            if ( Record( provider, ReferenceProviderStatus.Connected ) )
            {
                _libraries = libraries;
            }
        }
        catch ( ReferenceProviderException error )
        {
            Record( provider, error.Status );
        }
    }

    /// <summary>
    /// Keeps what the API said about <paramref name="provider"/> while it is still the one in use, which it is not after
    /// a disconnect or a new connection during the request; a refused key leaves the credential store at once.
    /// </summary>
    private bool Record( ZoteroWebProvider provider, ReferenceProviderStatus status )
    {
        if ( !ReferenceEquals( provider, _provider ) )
            return false;
        Status = status;
        if ( status == ReferenceProviderStatus.Unauthorized )
        {
            credentials.Delete( CredentialName );
        }

        return true;
    }
}
