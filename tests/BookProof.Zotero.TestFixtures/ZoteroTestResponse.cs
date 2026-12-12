using System.Globalization;
using System.Net;

namespace Vipl.BookProof.Zotero.TestFixtures;

/// <summary>Builds scripted Zotero responses consistently for the provider and Studio tests.</summary>
public static class ZoteroTestResponse
{
    public static HttpResponseMessage Create( string body, HttpStatusCode status, int? total, string version = "3", string? serverId = null )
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
