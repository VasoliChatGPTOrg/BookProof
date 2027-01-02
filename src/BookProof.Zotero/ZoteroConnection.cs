namespace Vipl.BookProof.Zotero;

/// <summary>
/// The reader's connection to Zotero Desktop: the saved choice to use it and the provider that reads it. The transport
/// is opened on first use and belongs to this connection. Disconnecting changes only the saved choice; records and
/// citations already in a project stay there.
/// </summary>
public sealed class ZoteroConnection( Func<bool> isConnected, Action<bool> saveConnection, Func<HttpMessageInvoker>? openTransport = null ) : IDisposable
{
    private readonly ZoteroTransport _transport = new( ZoteroSource.Desktop, openTransport );
    private ZoteroLocalProvider? _provider;

    /// <summary>Whether the reader connected Zotero and has not disconnected it since.</summary>
    public bool Connected => isConnected();

    /// <summary>What Zotero last answered; reading it asks nothing.</summary>
    public ReferenceProviderStatus LastAnswer => _provider?.LastAnswer ?? ReferenceProviderStatus.Connected;

    /// <summary>Reads the library and remembers what it read for when Zotero stops answering.</summary>
    public ReferenceLibraryReader Reader => field ??= new( Provider );

    /// <summary>The libraries Zotero last listed, offered again while it cannot be asked.</summary>
    private ImmutableArray<ReferenceLibraryInfo> _libraries = [];

    /// <summary>The libraries of the client, or those it listed earlier when it does not answer now.</summary>
    public async Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct )
    {
        try
        {
            _libraries = await Task.Run( () => Provider.LibrariesAsync( ct ), ct );
        }
        catch ( ReferenceProviderException )
        {
        }

        return _libraries;
    }

    private IReferenceProvider Provider => _provider ??= new ZoteroLocalProvider( _transport.Current );

    /// <summary>Asks Zotero for its state away from the interface thread.</summary>
    public Task<ReferenceProviderState> CheckAsync( CancellationToken ct ) => Task.Run( () => Provider.CheckAsync( ct ), ct );

    public void Remember( bool connected ) => saveConnection( connected );

    public void Dispose() => _transport.Dispose();
}
