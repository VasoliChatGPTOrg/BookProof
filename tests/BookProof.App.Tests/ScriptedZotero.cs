using System.Net;
using System.Net.Http;

namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Stands in for Zotero Desktop so no test reaches the network: it answers as the test's current
/// <see cref="State"/> says the real client would, and records every address it was asked for.
/// </summary>
internal sealed class ScriptedZotero : HttpMessageHandler
{
    /// <summary>What the scripted client is: absent unless a test says otherwise.</summary>
    internal static ReferenceProviderStatus State { get; set; } = ReferenceProviderStatus.NotRunning;

    internal static List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken )
    {
        var address = request.RequestUri!;
        Requests.Add( address );
        if ( State == ReferenceProviderStatus.NotRunning )
            return Task.FromException<HttpResponseMessage>( new HttpRequestException( "Connection refused" ) );

        if ( address.AbsolutePath == "/connector/ping" )
            return Task.FromResult( new HttpResponseMessage( State == ReferenceProviderStatus.InvalidResponse ? HttpStatusCode.NotFound : HttpStatusCode.OK ) );
        var response = new HttpResponseMessage( State == ReferenceProviderStatus.Disabled ? HttpStatusCode.Forbidden : HttpStatusCode.OK )
        {
            Content = new StringContent( State == ReferenceProviderStatus.Disabled ? "Local API is not enabled" : "Nothing to see here." )
        };
        response.Headers.Add( "Zotero-API-Version", State == ReferenceProviderStatus.Unsupported ? "4" : "3" );
        return Task.FromResult( response );
    }
}
