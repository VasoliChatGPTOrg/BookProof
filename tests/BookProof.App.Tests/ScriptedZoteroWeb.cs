using System.Globalization;
using System.Net;

namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Stands in for the Zotero web API so no test reaches the network. It answers as the test's current <see cref="State"/>
/// says the real API would, accepts only <see cref="ValidKey"/> and <see cref="ReplacementKey"/>, and records every
/// address and key it was sent. Either key may read its owner's library and group 88, not group 99.
/// </summary>
internal sealed class ScriptedZoteroWeb : HttpMessageHandler
{
    internal enum Answer
    {
        Library, Offline, Refused, Throttled
    }

    internal const string ValidKey = "GuiReaderKey000000000001";

    /// <summary>A second fake key of the same account, which a reader may enter to replace the first.</summary>
    internal const string ReplacementKey = "GuiReaderKey000000000002";

    /// <summary>How long a throttled answer asks to wait; longer than the provider's policy waits.</summary>
    internal const int ThrottledSeconds = 600;

    internal static Answer State { get; set; } = Answer.Library;

    internal static List<( HttpMethod Method, Uri Address, string? Key )> Requests { get; } = [];

    /// <summary>The credential store of the workspace composed last, which the scripted services gave a scripted transport.</summary>
    internal static ScriptedCredentialStore Credentials { get; set; } = new();

    protected override Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = request.Headers.TryGetValues( "Zotero-API-Key", out var keys ) ? keys.Single() : null;
        Requests.Add( ( request.Method, request.RequestUri!, key ) );
        switch ( State )
        {
            case Answer.Offline:
                return Task.FromException<HttpResponseMessage>( new HttpRequestException( "No such host is known." ) );
            case Answer.Throttled:
                var busy = Json( "Service unavailable", HttpStatusCode.ServiceUnavailable );
                busy.Headers.Add( "Retry-After", ThrottledSeconds.ToString( CultureInfo.InvariantCulture ) );
                return Task.FromResult( busy );
            case Answer.Library:
            case Answer.Refused:
            default:
                break;
        }

        if ( State == Answer.Refused || key is not ( ValidKey or ReplacementKey ) )
            return Task.FromResult( Json( "Invalid key", HttpStatusCode.Forbidden ) );
        return Task.FromResult( request.RequestUri!.AbsolutePath switch
        {
            "/keys/current" => Json( $$"""{ "key": "{{key}}", "userID": 7001, "username": "reader", "access": { "user": { "library": true, "write": true }, "groups": { "88": { "library": true } } } }""" ),
            "/users/7001/groups" => Json( """[ { "id": 88, "data": { "id": 88, "name": "Seminar" } }, { "id": 99, "data": { "id": 99, "name": "Hidden" } } ]""", 2 ),
            "/users/7001/items" => Json( "[" + Record( "WEBREC01", "user", "Na Drini ćuprija", "1945", "", "Andrić" ) + "," + Record( "KANT1781", "user", "Kritik der reinen Vernunft", "1781", "1", "Kant" ) + "]", 2 ),
            "/groups/88/items" => Json( "[" + Record( "SEMI0001", "group", "Seminar reader", "2020", "", "Seminar" ) + "]", 1 ),
            var path when path.EndsWith( "/collections", StringComparison.Ordinal ) => Json( "[]", 0 ),
            _ => Json( "Not found", HttpStatusCode.NotFound )
        } );
    }

    /// <summary>A record as the API serves it; KANT1781 is the desktop client's record of the same library and key.</summary>
    private static string Record( string key, string kind, string title, string date, string edition, string family ) => $$"""
        { "key": "{{key}}", "version": 7, "library": { "type": "{{kind}}", "id": {{( kind == "user" ? 7001 : 88 )}} },
          "data": { "itemType": "book", "title": "{{title}}", "date": "{{date}}", "edition": "{{edition}}", "creators": [ { "creatorType": "author", "lastName": "{{family}}" } ] } }
        """;

    private static HttpResponseMessage Json( string body, HttpStatusCode status = HttpStatusCode.OK, int? total = null )
    {
        var response = new HttpResponseMessage( status )
        {
            Content = new StringContent( body )
        };
        response.Headers.Add( "Zotero-API-Version", "3" );
        if ( total is { } count )
        {
            response.Headers.Add( "Total-Results", count.ToString( CultureInfo.InvariantCulture ) );
        }

        return response;
    }

    private static HttpResponseMessage Json( string body, int total ) => Json( body, HttpStatusCode.OK, total );
}
