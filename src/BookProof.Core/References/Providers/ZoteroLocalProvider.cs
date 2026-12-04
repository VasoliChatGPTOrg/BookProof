using System.Globalization;
using System.Net;
using System.Net.Http;

namespace Vipl.BookProof.Core;

/// <summary>
/// Reads the library of Zotero Desktop through its local API on this computer. Requests go only to a loopback
/// address, only read, are bounded in time and size, and never touch Zotero's database or files.
/// </summary>
public sealed class ZoteroLocalProvider : IReferenceProvider
{
    /// <summary>Where Zotero Desktop listens unless its port was changed.</summary>
    private static readonly Uri DefaultEndpoint = new( "http://127.0.0.1:23119/" );

    /// <summary>The version of the Zotero API this provider reads.</summary>
    private const int ApiVersion = 3;

    /// <summary>How long one request may take before Zotero counts as not answering.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds( 10 );

    /// <summary>The largest response read; a page of records is far smaller.</summary>
    private const int MaximumResponseBytes = 16 * 1024 * 1024;

    private const string PingPath = "connector/ping";
    private const string ApiPath = "api/";
    private const string ApiVersionHeader = "Zotero-API-Version";
    private const string InstanceHeader = "Zotero-Server-ID";
    private const string TotalHeader = "Total-Results";
    private const string OwnLibraryPath = "users/0";

    private readonly HttpMessageInvoker _transport;
    private readonly Uri _endpoint;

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
            throw new ArgumentException( ErrorText.ReferenceProviderLoopbackOnly, nameof( endpoint ) );
        }

        _transport = transport;
        _endpoint = endpoint;
    }

    public string Id => ZoteroItems.Provider;

    public async Task<ReferenceProviderState> CheckAsync( CancellationToken ct = default )
    {
        try
        {
            using var ping = await SendAsync( PingPath, ct ).ConfigureAwait( false );
            if ( ping.StatusCode != HttpStatusCode.OK )
                return new( ReferenceProviderStatus.InvalidResponse );
            using var api = await SendAsync( ApiPath, ct ).ConfigureAwait( false );
            return new( StatusOf( api ), Header( api, InstanceHeader ) );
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
        var ( sample, _ ) = await ReadAsync( ApiPath + OwnLibraryPath + "/items?format=json&include=data&limit=1" + BibliographicOnly(), ct ).ConfigureAwait( false );
        var own = ZoteroItems.ReadItems( sample, 0, 0, ct ).Items.FirstOrDefault()?.Key.Library ?? ZoteroItems.LibraryId( false, 0 );
        return [ new( own, ErrorText.ReferenceProviderOwnLibrary, false ), .. ZoteroItems.ReadGroups( groups, ct ) ];
    }

    public async Task<ImmutableArray<ReferenceCollection>> CollectionsAsync( string library, CancellationToken ct = default )
    {
        var ( json, _ ) = await ReadAsync( ApiPath + ZoteroItems.LibraryPath( library, true ) + "/collections?format=json&sort=title", ct ).ConfigureAwait( false );
        return ZoteroItems.ReadCollections( json, library, ct );
    }

    public async Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( query );
        if ( query.Start < 0 || query.Limit is < 1 or > ReferenceQuery.MaximumPage )
        {
            throw new ArgumentOutOfRangeException( nameof( query ) );
        }

        var scope = ZoteroItems.LibraryPath( query.Library, true ) + ( query.Collection is null ? "" : "/collections/" + Uri.EscapeDataString( query.Collection ) );
        var search = string.IsNullOrWhiteSpace( query.Search ) ? "" : "&qmode=titleCreatorYear&q=" + Uri.EscapeDataString( query.Search.Trim() );
        var path = string.Create( CultureInfo.InvariantCulture, $"{ApiPath}{scope}/items?format=json&include=data&sort=title&direction=asc&start={query.Start}&limit={query.Limit}" );
        var ( json, total ) = await ReadAsync( path + BibliographicOnly() + search, ct ).ConfigureAwait( false );
        return ZoteroItems.ReadItems( json, total, query.Start, ct );
    }

    private static string BibliographicOnly() => string.Concat( ZoteroItems.NonBibliographicTypes.Select( type => "&itemType=-" + type ) );

    /// <summary>The body of a successful API response and the size of the whole result it is a page of.</summary>
    private async Task<( ReadOnlyMemory<byte> Json, int Total )> ReadAsync( string path, CancellationToken ct )
    {
        using var response = await SendAsync( path, ct ).ConfigureAwait( false );
        var status = StatusOf( response );
        if ( status != ReferenceProviderStatus.Connected )
        {
            throw new ReferenceProviderException( status, ErrorText.ReferenceProviderInvalidResponse );
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource( ct );
        timeout.CancelAfter( RequestTimeout );
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync( timeout.Token ).ConfigureAwait( false );
            using var buffer = new MemoryStream();
            var chunk = new byte[ 81920 ];
            int read;
            while ( ( read = await body.ReadAsync( chunk, timeout.Token ).ConfigureAwait( false ) ) > 0 )
            {
                if ( buffer.Length + read > MaximumResponseBytes )
                {
                    throw new ReferenceProviderException( ReferenceProviderStatus.InvalidResponse, ErrorText.ReferenceProviderInvalidResponse );
                }

                buffer.Write( chunk, 0, read );
            }

            return ( buffer.ToArray(), int.TryParse( Header( response, TotalHeader ), NumberStyles.None, CultureInfo.InvariantCulture, out var total ) ? total : 0 );
        }
        catch ( Exception error ) when ( error is HttpRequestException or IOException and not ReferenceProviderException || error is OperationCanceledException && !ct.IsCancellationRequested )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.NotRunning, ErrorText.ReferenceProviderNotRunning, error );
        }
    }

    /// <summary>What an API response says about the provider: closed to other applications, another API version, or readable.</summary>
    private static ReferenceProviderStatus StatusOf( HttpResponseMessage response ) => response.StatusCode switch
    {
        HttpStatusCode.Forbidden => ReferenceProviderStatus.Disabled,
        HttpStatusCode.NotImplemented => ReferenceProviderStatus.Unsupported,
        HttpStatusCode.OK when Header( response, ApiVersionHeader ) == ApiVersion.ToString( CultureInfo.InvariantCulture ) => ReferenceProviderStatus.Connected,
        HttpStatusCode.OK when Header( response, ApiVersionHeader ) is not null => ReferenceProviderStatus.Unsupported,
        _ => ReferenceProviderStatus.InvalidResponse
    };

    private static string? Header( HttpResponseMessage response, string name ) =>
        response.Headers.TryGetValues( name, out var values ) ? values.FirstOrDefault() : null;

    /// <summary>One bounded GET; a refused connection or a request that outlasts its time means Zotero is not running.</summary>
    private async Task<HttpResponseMessage> SendAsync( string path, CancellationToken ct )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource( ct );
        timeout.CancelAfter( RequestTimeout );
        using var request = new HttpRequestMessage( HttpMethod.Get, new Uri( _endpoint, path ) );
        request.Headers.Add( ApiVersionHeader, ApiVersion.ToString( CultureInfo.InvariantCulture ) );
        try
        {
            return await _transport.SendAsync( request, timeout.Token ).ConfigureAwait( false );
        }
        catch ( Exception error ) when ( error is HttpRequestException or IOException || error is OperationCanceledException && !ct.IsCancellationRequested )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.NotRunning, ErrorText.ReferenceProviderNotRunning, error );
        }
    }
}
