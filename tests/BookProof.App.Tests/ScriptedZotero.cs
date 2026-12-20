using System.Globalization;
using System.Net;
using System.Web;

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
        var ( body, total ) = State == ReferenceProviderStatus.Connected ? Library( address ) : ( "Nothing to see here.", 0 );
        var response = new HttpResponseMessage( State == ReferenceProviderStatus.Disabled ? HttpStatusCode.Forbidden : HttpStatusCode.OK )
        {
            Content = new StringContent( State == ReferenceProviderStatus.Disabled ? "Local API is not enabled" : body )
        };
        response.Headers.Add( "Zotero-API-Version", State == ReferenceProviderStatus.Unsupported ? "4" : "3" );
        response.Headers.Add( "Total-Results", total.ToString( CultureInfo.InvariantCulture ) );
        return Task.FromResult( response );
    }

    /// <summary>How many generated records follow the named ones, so the library spans several pages.</summary>
    internal const int GeneratedRecords = 230;

    /// <summary>The scripted library: two editions of one title, a non-Latin work, then generated reports.</summary>
    private static readonly ( string Key, string Title, string Date, string Edition, string Family )[] Records =
    [
        ( "KANT1781", "Kritik der reinen Vernunft", "1781", "1", "Kant" ),
        ( "KANT1787", "Kritik der reinen Vernunft", "1787", "2", "Kant" ),
        ( "ANDR1954", "Проклета авлија", "1954", "", "Андрић" ),
        .. Enumerable.Range( 1, GeneratedRecords ).Select( number => ( $"REPORT{number:000}", $"Annual report {number:000}", "2000", "", "Office" ) )
    ];

    /// <summary>Answers the library paths a connected client serves: groups, collections and searched pages of items.</summary>
    private static ( string Body, int Total ) Library( Uri address )
    {
        if ( !address.AbsolutePath.EndsWith( "/items", StringComparison.Ordinal ) )
            return ( address.AbsolutePath.EndsWith( "/collections", StringComparison.Ordinal ) ? """[ { "key": "COLL0001", "data": { "key": "COLL0001", "name": "Philosophy" }, "meta": { "numItems": 2 } } ]""" : "[]", 0 );
        var query = HttpUtility.ParseQueryString( address.Query );
        var search = query[ "q" ] ?? "";
        // #387 and #659: even a page with no usable records consumes a position in the provider's result.
        if ( search == "paged" )
        {
            return query[ "start" ] switch
            {
                "0" => ( """[{"key":"NOTE0001","data":{"itemType":"note"}}]""", 2 ),
                "1" => ( """[{"key":"BOOK0001","library":{"type":"user","id":7001},"data":{"itemType":"book","title":"Paged book"}}]""", 2 ),
                _ => ( "[]", 2 )
            };
        }
        var matching = Records
            .Where( record => record.Title.Contains( search, StringComparison.OrdinalIgnoreCase ) || record.Family.Contains( search, StringComparison.OrdinalIgnoreCase ) )
            .Where( record => !address.AbsolutePath.Contains( "/collections/", StringComparison.Ordinal ) || record.Family == "Kant" )
            .ToArray();
        var page = matching
            .Skip( int.Parse( query[ "start" ] ?? "0", CultureInfo.InvariantCulture ) )
            .Take( int.Parse( query[ "limit" ] ?? "1", CultureInfo.InvariantCulture ) )
            .Select( record => $$"""
                { "key": "{{record.Key}}", "version": 7, "library": { "type": "user", "id": 7001 },
                  "data": { "itemType": "book", "title": "{{record.Title}}", "date": "{{record.Date}}", "edition": "{{record.Edition}}", "creators": [ { "creatorType": "author", "lastName": "{{record.Family}}" } ] } }
                """ );
        return ( "[" + string.Join( ",", page ) + "]", matching.Length );
    }
}
