using Vipl.BookProof.Zotero;

namespace Vipl.BookProof.App.References;

/// <summary>Whether the reader chose to read references from Zotero Desktop on this computer.</summary>
internal enum ZoteroLink
{
    Disconnected, Connected
}

/// <summary>
/// The reader's connection to Zotero Desktop: the saved choice to use it and the provider that reads it. The transport
/// is opened on first use and belongs to this connection. Disconnecting changes only the saved choice; records and
/// citations already in a project stay there.
/// </summary>
internal sealed class ZoteroConnection( string settingsPath, Func<HttpMessageInvoker> openTransport ) : IDisposable
{
    internal const string SettingsFileName = "zotero.json";
    private readonly PreferenceStore<ZoteroLink> _store = PreferenceStore.Choice( settingsPath, ZoteroLink.Disconnected, ZoteroPreferenceJson.Default.ZoteroLink );
    private HttpMessageInvoker? _transport;
    private ZoteroLocalProvider? _provider;

    /// <summary>A transport that reaches this computer directly: no proxy and no redirect can send a request elsewhere.</summary>
    internal static HttpMessageInvoker LoopbackTransport()
    {
        if ( OperatingSystem.IsBrowser() )
        {
            throw new PlatformNotSupportedException( UiText.ZoteroDesktopOnly );
        }

        return new( new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false
        } );
    }

    /// <summary>Whether the reader connected Zotero and has not disconnected it since.</summary>
    internal bool Connected => _store.Current == ZoteroLink.Connected;

    /// <summary>Reads the library and remembers what it read for when Zotero stops answering.</summary>
    internal ReferenceLibraryReader Reader => field ??= new( Provider );

    /// <summary>The libraries Zotero last listed, offered again while it cannot be asked.</summary>
    private ImmutableArray<ReferenceLibraryInfo> _libraries = [];

    /// <summary>The libraries of the client, or those it listed earlier when it does not answer now.</summary>
    internal async Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct )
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

    private IReferenceProvider Provider => _provider ??= new ZoteroLocalProvider( _transport ??= openTransport() );

    /// <summary>Asks Zotero for its state away from the interface thread.</summary>
    internal Task<ReferenceProviderState> CheckAsync( CancellationToken ct ) => Task.Run( () => Provider.CheckAsync( ct ), ct );

    internal void Remember( bool connected ) => _store.Write( connected ? ZoteroLink.Connected : ZoteroLink.Disconnected );

    public void Dispose() => _transport?.Dispose();
}
