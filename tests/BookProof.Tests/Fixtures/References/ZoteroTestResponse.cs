using System.Globalization;
using System.Net;

namespace Vipl.BookProof.Tests.Fixtures;

/// <summary>Builds scripted Zotero responses consistently for the provider and Studio tests.</summary>
internal static class ZoteroTestResponse
{
    internal static HttpResponseMessage Create( string body, HttpStatusCode status, int? total, string version = "3", string? serverId = null )
    {
        var response = new HttpResponseMessage( status )
        {
            Content = new StringContent( body )
        };
        response.Headers.Add( "Zotero-API-Version", version );
        if ( serverId is not null )
        {
            response.Headers.Add( "Zotero-Server-ID", serverId );
        }
        if ( total is { } count )
        {
            response.Headers.Add( "Total-Results", count.ToString( CultureInfo.InvariantCulture ) );
        }

        return response;
    }
}
