using System.Net;
using Vipl.BookProof.Zotero.Localization;

namespace Vipl.BookProof.Zotero;

/// <summary>
/// Reads the library of Zotero Desktop through its local API on this computer. Requests go only to a loopback
/// address, only read, are bounded in time and size, and never touch Zotero's database or files.
/// </summary>
public sealed class ZoteroLocalProvider : IReferenceProvider
{
    /// <summary>Where Zotero Desktop listens unless its port was changed.</summary>
    private static readonly Uri DefaultEndpoint = new( "http://127.0.0.1:23119/" );

    /// <summary>How long one request may take before Zotero counts as not answering.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds( 10 );

    private const string PingPath = "connector/ping";
    private const string ApiPath = "api/";
    private const string InstanceHeader = "Zotero-Server-ID";
    private const string OwnLibraryPath = "users/0";

    private readonly HttpMessageInvoker _transport;
    private readonly Uri _endpoint;

    // Requests run on other threads than the interface that reads the answer.
    private volatile ReferenceProviderStatus _answer = ReferenceProviderStatus.Connected;

    /// <summary>What Zotero last answered. Before the first request nothing speaks against the connection.</summary>
    public ReferenceProviderStatus LastAnswer => _answer;

    /// <summary>
    /// A provider that sends through <paramref name="transport"/>. An <paramref name="endpoint"/> that is not a loopback
    /// HTTP address is refused, so the desktop library is never read from another machine.
    /// </summary>
    public ZoteroLocalProvider( HttpMessageInvoker transport, Uri? endpoint = null )
    {
        ArgumentNullException.ThrowIfNull( transport );
        endpoint ??= DefaultEndpoint;
        if ( !endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttp || !endpoint.IsLoopback || endpoint.AbsolutePath != "/" )
        {
            throw new ArgumentException( ZoteroErrors.ReferenceProviderLoopbackOnly, nameof( endpoint ) );
        }

        _transport = transport;
        _endpoint = endpoint;
    }

    public async Task<ReferenceProviderState> CheckAsync( CancellationToken ct = default )
    {
        var state = await AskAsync( ct ).ConfigureAwait( false );
        _answer = state.Status;
        return state;
    }

    private async Task<ReferenceProviderState> AskAsync( CancellationToken ct )
    {
        try
        {
            using var ping = await SendAsync( PingPath, ct ).ConfigureAwait( false );
            if ( ping.StatusCode != HttpStatusCode.OK )
                return new( ReferenceProviderStatus.InvalidResponse );
            using var api = await SendAsync( ApiPath, ct ).ConfigureAwait( false );
            return new( StatusOf( api ), ZoteroHttp.Header( api, InstanceHeader ) );
        }
        catch ( ReferenceProviderException error )
        {
            return new( error.Status );
        }
    }

    public async Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct = default )
    {
        var ( groups, _ ) = await ReadAsync( ApiPath + OwnLibraryPath + "/groups", ct ).ConfigureAwait( false );
        // The account ID of the reader's own library is on its objects; one of them names the library as the web API does.
        var ( sample, _ ) = await ReadAsync( ApiPath + OwnLibraryPath + "/items?format=json&include=data&limit=1" + ZoteroItems.BibliographicOnly(), ct ).ConfigureAwait( false );
        var own = ZoteroItems.ReadItems( sample, 0, 0, ct ).Items.FirstOrDefault()?.Key.Library ?? ZoteroItems.LibraryId( false, 0 );
        return [ new( own, ZoteroErrors.ReferenceProviderOwnLibrary, false ), .. ZoteroItems.ReadGroups( groups, ct ) ];
    }

    public async Task<ImmutableArray<ReferenceCollection>> CollectionsAsync( string library, CancellationToken ct = default )
    {
        var ( json, _ ) = await ReadAsync( ApiPath + ZoteroItems.LibraryPath( library, true ) + "/collections?format=json&sort=title", ct ).ConfigureAwait( false );
        return ZoteroItems.ReadCollections( json, library, ct );
    }

    public async Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default )
    {
        var ( json, total ) = await ReadAsync( ApiPath + ZoteroItems.ItemsPath( query, true ), ct ).ConfigureAwait( false );
        return ZoteroItems.ReadItems( json, total, query.Start, ct );
    }

    /// <summary>The body of a successful API response and the size of the whole result it is a page of.</summary>
    private async Task<( ReadOnlyMemory<byte> Json, int Total )> ReadAsync( string path, CancellationToken ct )
    {
        try
        {
            using var response = await SendAsync( path, ct ).ConfigureAwait( false );
            var status = StatusOf( response );
            if ( status != ReferenceProviderStatus.Connected )
            {
                throw new ReferenceProviderException( status, ZoteroErrors.ReferenceProviderInvalidResponse );
            }

            var body = await ZoteroHttp.ReadBodyAsync( response, RequestTimeout, ZoteroErrors.ReferenceProviderNotRunning, ct ).ConfigureAwait( false );
            _answer = status;
            return ( body, ZoteroHttp.Total( response ) );
        }
        catch ( ReferenceProviderException error )
        {
            _answer = error.Status;
            throw;
        }
    }

    /// <summary>What an API response says about the provider: closed to other applications, another API version, or readable.</summary>
    private static ReferenceProviderStatus StatusOf( HttpResponseMessage response ) => response.StatusCode switch
    {
        HttpStatusCode.Forbidden => ReferenceProviderStatus.Disabled,
        HttpStatusCode.NotImplemented => ReferenceProviderStatus.Unsupported,
        HttpStatusCode.OK when ZoteroHttp.SpeaksApiVersion( response, true ) => ReferenceProviderStatus.Connected,
        HttpStatusCode.OK when ZoteroHttp.Header( response, ZoteroHttp.ApiVersionHeader ) is not null => ReferenceProviderStatus.Unsupported,
        _ => ReferenceProviderStatus.InvalidResponse
    };

    /// <summary>One bounded GET; a refused connection or a request that outlasts its time means Zotero is not running.</summary>
    private Task<HttpResponseMessage> SendAsync( string path, CancellationToken ct ) =>
        ZoteroHttp.SendAsync( _transport, new Uri( _endpoint, path ), [], RequestTimeout, ZoteroErrors.ReferenceProviderNotRunning, ct );
}
