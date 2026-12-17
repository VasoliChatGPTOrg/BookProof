using Vipl.BookProof.Zotero.Localization;
using System.Globalization;

namespace Vipl.BookProof.Zotero;

/// <summary>
/// The HTTP exchange shared by the Zotero desktop and web providers: one bounded GET of API version 3 and a response
/// body read up to a fixed size. A connection that fails or outlasts its time is reported as not answering.
/// </summary>
internal static class ZoteroHttp
{
    /// <summary>The version of the Zotero API both providers read.</summary>
    private const int ApiVersion = 3;

    /// <summary>The largest response read; a page of records is far smaller.</summary>
    private const int MaximumResponseBytes = 16 * 1024 * 1024;

    internal const string ApiVersionHeader = "Zotero-API-Version";
    private const string TotalHeader = "Total-Results";

    private const int ReadChunkBytes = 81920;

    internal static string? Header( HttpResponseMessage response, string name ) =>
        response.Headers.TryGetValues( name, out var values ) ? values.FirstOrDefault() : null;

    /// <summary>Whether the response names the API version these providers read; <paramref name="required"/> refuses a response that names none.</summary>
    internal static bool SpeaksApiVersion( HttpResponseMessage response, bool required ) => Header( response, ApiVersionHeader ) switch
    {
        null => !required,
        var version => version == ApiVersion.ToString( CultureInfo.InvariantCulture )
    };

    /// <summary>The size of the whole result a page belongs to, or 0 when the response does not say.</summary>
    internal static int Total( HttpResponseMessage response ) =>
        int.TryParse( Header( response, TotalHeader ), NumberStyles.None, CultureInfo.InvariantCulture, out var total ) ? total : 0;

    /// <summary>
    /// Sends one GET to <paramref name="address"/> with <paramref name="headers"/> and the API version. A refused
    /// connection or a request that outlasts <paramref name="timeout"/> throws <see cref="ReferenceProviderStatus.NotRunning"/>
    /// with <paramref name="unreachable"/>; cancellation by the caller is not turned into that state.
    /// </summary>
    internal static async Task<HttpResponseMessage> SendAsync( HttpMessageInvoker transport, Uri address, IEnumerable<KeyValuePair<string, string>> headers, TimeSpan timeout,
        string unreachable, CancellationToken ct )
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource( ct );
        limit.CancelAfter( timeout );
        using var request = new HttpRequestMessage( HttpMethod.Get, address );
        request.Headers.Add( ApiVersionHeader, ApiVersion.ToString( CultureInfo.InvariantCulture ) );
        foreach ( var ( name, value ) in headers )
        {
            request.Headers.Add( name, value );
        }

        try
        {
            return await transport.SendAsync( request, limit.Token ).ConfigureAwait( false );
        }
        catch ( Exception error ) when ( Unreachable( error, ct ) )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.NotRunning, unreachable, error );
        }
    }

    /// <summary>The body of <paramref name="response"/>, refused as invalid beyond <see cref="MaximumResponseBytes"/>.</summary>
    internal static async Task<ReadOnlyMemory<byte>> ReadBodyAsync( HttpResponseMessage response, TimeSpan timeout, string unreachable, CancellationToken ct )
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource( ct );
        limit.CancelAfter( timeout );
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync( limit.Token ).ConfigureAwait( false );
            using var buffer = new MemoryStream();
            var chunk = new byte[ ReadChunkBytes ];
            int read;
            while ( ( read = await body.ReadAsync( chunk, limit.Token ).ConfigureAwait( false ) ) > 0 )
            {
                if ( buffer.Length + read > MaximumResponseBytes )
                {
                    throw new ReferenceProviderException( ReferenceProviderStatus.InvalidResponse, ZoteroErrors.ReferenceProviderInvalidResponse );
                }

                await buffer.WriteAsync( chunk.AsMemory( 0, read ), limit.Token ).ConfigureAwait( false );
            }

            return buffer.ToArray();
        }
        catch ( Exception error ) when ( error is not ReferenceProviderException && Unreachable( error, ct ) )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.NotRunning, unreachable, error );
        }
    }

    /// <summary>A failed connection, a broken transfer or a time limit, but not cancellation by the caller.</summary>
    private static bool Unreachable( Exception error, CancellationToken ct ) =>
        error is HttpRequestException or IOException || error is OperationCanceledException && !ct.IsCancellationRequested;
}
