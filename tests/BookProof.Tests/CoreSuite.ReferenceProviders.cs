using System.Net;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>A transport that answers each request from a function and records what was asked, without a network.</summary>
    private sealed class ScriptedTransport( Func<HttpRequestMessage, HttpResponseMessage> answer ) : HttpMessageHandler
    {
        internal List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add( request.RequestUri! );
            return Task.FromResult( answer( request ) );
        }
    }

    /// <summary>A Zotero API answer: the body with the headers every response of version 3 carries.</summary>
    private static HttpResponseMessage ZoteroAnswer( string body, int? total = null, HttpStatusCode status = HttpStatusCode.OK, string version = "3" )
    {
        var response = new HttpResponseMessage( status )
        {
            Content = new StringContent( body )
        };
        response.Headers.Add( "Zotero-API-Version", version );
        response.Headers.Add( "Zotero-Server-ID", "desk-1" );
        if ( total is { } count )
        {
            response.Headers.Add( "Total-Results", count.ToString( System.Globalization.CultureInfo.InvariantCulture ) );
        }

        return response;
    }

    /// <summary>Whether a Zotero API request asked for <paramref name="page"/> of <paramref name="search"/> over bibliographic records only.</summary>
    private static bool AsksForPage( Uri asked, string page, string search ) =>
        asked.Query.Contains( page, StringComparison.Ordinal ) && asked.Query.Contains( search, StringComparison.Ordinal )
        && asked.Query.Contains( "itemType=-attachment&itemType=-note&itemType=-annotation", StringComparison.Ordinal );

    /// <summary>Whether <paramref name="action"/> ends with <typeparamref name="TError"/> (or a kind of it).</summary>
    private static async Task<bool> RefusedAsync<TError>( Func<Task> action ) where TError : Exception
    {
        try
        {
            await action().ConfigureAwait( false );
            return false;
        }
        catch ( TError )
        {
            return true;
        }
    }

    private static Task<bool> Refused<TError>( Action action ) where TError : Exception => RefusedAsync<TError>( () =>
    {
        action();
        return Task.CompletedTask;
    } );

    private const string ZoteroCollections = """
        [
          { "key": "COLL0001", "data": { "key": "COLL0001", "name": "Novels", "parentCollection": false }, "meta": { "numItems": 12 } },
          { "key": "COLL0002", "data": { "key": "COLL0002", "name": "Short", "parentCollection": "COLL0001" }, "meta": {} }
        ]
        """;

    private const string ZoteroItemsPage = """
        [
          { "key": "KANT1781", "version": 41, "library": { "type": "user", "id": 7001, "name": "Reader" },
            "data": { "key": "KANT1781", "itemType": "book", "title": "Kritik der reinen Vernunft", "date": "1781", "edition": "1", "language": "de",
                      "ISBN": "978-3-16-148410-0", "creators": [ { "creatorType": "author", "firstName": "Immanuel", "lastName": "Kant" }, { "creatorType": "editor", "name": "Akademie der Wissenschaften" } ] } },
          { "key": "ANDR1945", "version": 42, "library": { "type": "group", "id": 88, "name": "Seminar" },
            "data": { "key": "ANDR1945", "itemType": "bookSection", "title": "Проклета авлија", "date": "1954", "bookTitle": "Сабрана дела",
                      "creators": [ { "creatorType": "author", "firstName": "Иво", "lastName": "Андрић" }, { "creatorType": "", "lastName": "Nameless" } ] } },
          { "key": "NOTE0001", "version": 43, "library": { "type": "user", "id": 7001 }, "data": { "itemType": "note", "note": "<p>not a work</p>" } },
          { "version": 44, "data": { "itemType": "book", "title": "No key" } }
        ]
        """;

    private async Task ReferenceProviderChecks()
    {
        await Test( "The Zotero desktop provider reports running, disabled, unsupported, absent and invalid clients from their real answers",
            async () =>
            {
                var running = await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : ZoteroAnswer( "Nothing to see here." ) ).ConfigureAwait( false );
                Check( running == new ReferenceProviderState( ReferenceProviderStatus.Connected, "desk-1" ), "A running client with the local API is not connected: " + running );
                Check( ( await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : ZoteroAnswer( "Local API is not enabled", status: HttpStatusCode.Forbidden ) ).ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Disabled,
                    "A client that refuses other applications is not reported as disabled" );
                Check( ( await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : ZoteroAnswer( "", version: "4" ) ).ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Unsupported,
                    "Another API version is not reported as unsupported" );
                Check( ( await State( _ => throw new HttpRequestException( "Connection refused" ) ).ConfigureAwait( false ) ).Status == ReferenceProviderStatus.NotRunning, "A refused connection is not reported as not running" );
                Check( ( await State( _ => new( HttpStatusCode.NotFound ) ).ConfigureAwait( false ) ).Status == ReferenceProviderStatus.InvalidResponse, "Another program on the port is not reported as an invalid response" );
                Check( ( await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : new( HttpStatusCode.OK )
                {
                    Content = new StringContent( "<html/>" )
                } ).ConfigureAwait( false ) ).Status == ReferenceProviderStatus.InvalidResponse,
                    "An answer without the API headers is not reported as invalid" );

                using var remote = new HttpMessageInvoker( new ScriptedTransport( _ => new( HttpStatusCode.OK ) ) );
                Check( await Refused<ArgumentException>( () => _ = new ZoteroLocalProvider( remote, new( "http://zotero.example/" ) ) ).ConfigureAwait( false ) && await Refused<ArgumentException>( () => _ = new ZoteroLocalProvider( remote, new( "https://127.0.0.1:23119/" ) ) ).ConfigureAwait( false ),
                    "A provider was created for an address that is not plain loopback" );
                return;

                async Task<ReferenceProviderState> State( Func<HttpRequestMessage, HttpResponseMessage> answer )
                {
                    using var transport = new HttpMessageInvoker( new ScriptedTransport( answer ) );
                    return await new ZoteroLocalProvider( transport ).CheckAsync().ConfigureAwait( false );
                }

                static bool Ping( HttpRequestMessage request ) => request.RequestUri!.AbsolutePath == "/connector/ping";
            } ).ConfigureAwait( false );

        // Issue #384 (Zotero Desktop through its local API): the provider reads libraries, collections and pages of records
        // with stable identities, never writes and accepts only loopback addresses.
        await Test( "The Zotero desktop provider reads libraries, collections and pages of records with stable identities, without writing and only on loopback",
            async () =>
            {
                var handler = new ScriptedTransport( request => request.RequestUri!.AbsolutePath switch
                {
                    "/api/users/0/groups" => ZoteroAnswer( """[ { "id": 88, "version": 3, "data": { "id": 88, "name": "Seminar" } }, { "data": { "name": "No id" } } ]""" ),
                    "/api/groups/88/collections" => ZoteroAnswer( ZoteroCollections ),
                    "/api/users/0/items" or "/api/groups/88/collections/COLL0001/items" => ZoteroAnswer( ZoteroItemsPage, 250 ),
                    "/api/users/0/broken/items" => ZoteroAnswer( "{ not json" ),
                    _ => new( HttpStatusCode.NotFound )
                } );
                using var transport = new HttpMessageInvoker( handler );
                var provider = new ZoteroLocalProvider( transport );

                var libraries = await provider.LibrariesAsync().ConfigureAwait( false );
                Check( libraries.Select( library => ( library.Id, library.Group ) ).SequenceEqual( [ ( "user:7001", false ), ( "group:88", true ) ] ) && libraries[ 1 ].Name == "Seminar",
                    "The libraries are not the reader's own under its account ID and the group: " + string.Join( ", ", libraries ) );
                var collections = await provider.CollectionsAsync( "group:88" ).ConfigureAwait( false );
                Check( collections.SequenceEqual( [ new( "group:88", "COLL0001", "Novels", null, 12 ), new( "group:88", "COLL0002", "Short", "COLL0001", 0 ) ] ), "The collections were not read with their parents and counts" );

                var page = await provider.ItemsAsync( new( "user:7001", Search: " Kant & co ", Start: 100, Limit: 50 ) ).ConfigureAwait( false );
                var asked = handler.Requests[ ^ 1 ];
                Check( AsksForPage( asked, "start=100&limit=50", "q=Kant%20%26%20co" ), "The page, the escaped search or the bibliographic filter were not requested: " + asked.Query );
                Check( page is { Total: 250, Start: 100, Skipped: 2 } && page.Items.Select( item => item.Key ).SequenceEqual( [ new( "zotero", "user:7001", "KANT1781" ), new( "zotero", "group:88", "ANDR1945" ) ] ),
                    "The page does not hold the two works with their provider, library and item identity" );
                var kant = page.Items[ 0 ];
                Check( kant is { Version: "41", Metadata: { Type: "book", Title: "Kritik der reinen Vernunft", Date: "1781", Edition: "1", Language: "de", Isbn: "978-3-16-148410-0" } }
                       && kant.Metadata.Creators.SequenceEqual( [ new( "author", "Kant", "Immanuel" ), new( "editor", Literal: "Akademie der Wissenschaften" ) ] ),
                    "The book's metadata snapshot is incomplete" );
                Check( page.Items[ 1 ].Metadata is { Type: "chapter", Title: "Проклета авлија", Container: "Сабрана дела" } && page.Items[ 1 ].Metadata.Creators.Single() == new BibliographicCreator( "author", "Андрић", "Иво" ),
                    "Non-Latin metadata, the CSL type or the container were not kept, or a creator without a role was" );
                new CitationLibrary
                {
                    Items = page.Items
                }.Validate();

                var inCollection = await provider.ItemsAsync( new( "group:88", "COLL0001" ) ).ConfigureAwait( false );
                Check( inCollection.Items.Length == 2 && handler.Requests[ ^ 1 ].AbsolutePath == "/api/groups/88/collections/COLL0001/items", "A collection was not read through its own path" );
                Check( handler.Requests.All( uri => uri is { IsLoopback: true, Scheme: "http" } ), "A request left the loopback address" );

                Check( await RefusedAsync<ArgumentException>( () => provider.CollectionsAsync( "elsewhere:1" ) ).ConfigureAwait( false ) && await RefusedAsync<ArgumentOutOfRangeException>( () => provider.ItemsAsync( new( "user:7001", Limit: 101 ) ) ).ConfigureAwait( false ),
                    "An unknown library or an oversized page was requested" );
                using var cancelled = new CancellationTokenSource();
                await cancelled.CancelAsync().ConfigureAwait( false );
                Check( await RefusedAsync<OperationCanceledException>( () => provider.ItemsAsync( new( "user:7001" ), cancelled.Token ) ).ConfigureAwait( false ), "A cancelled read was not cancelled" );
            } ).ConfigureAwait( false );

        await Test( "A library reader returns live pages and, when the client stops answering, only records it read earlier, marked offline",
            async () =>
            {
                var running = true;
                using var transport = new HttpMessageInvoker( new ScriptedTransport( _ => running ? ZoteroAnswer( ZoteroItemsPage, 4 ) : throw new HttpRequestException( "gone" ) ) );
                var reader = new ReferenceLibraryReader( new ZoteroLocalProvider( transport ) );
                var live = await reader.ReadAsync( new( "user:7001", Search: "  " ) ).ConfigureAwait( false );
                Check( live is { Offline: false, Page.Items.Length: 2 }, "A live page was not returned" );

                running = false;
                var same = await reader.ReadAsync( new( "user:7001" ) ).ConfigureAwait( false );
                Check( same.Offline && same.Page.Items.SequenceEqual( live.Page.Items ), "The page read earlier is not offered offline" );
                var searched = await reader.ReadAsync( new( "user:7001", Search: "андрић авлија" ) ).ConfigureAwait( false );
                Check( searched is { Offline: true, Page.Total: 1 } && searched.Page.Items.Single().Key.Item == "ANDR1945", "An offline search does not match remembered non-Latin creators and titles" );
                Check( ( await reader.ReadAsync( new( "user:7001", Search: "978-3-16" ) ).ConfigureAwait( false ) ).Page.Items.Single().Key.Item == "KANT1781" && ( await reader.ReadAsync( new( "user:7001", Search: "1781 kant" ) ).ConfigureAwait( false ) ).Page.Total == 1,
                    "An offline search does not match identifiers or year with creator" );
                Check( ( await reader.ReadAsync( new( "user:7001", Search: "Hegel" ) ).ConfigureAwait( false ) ).Page is { Total: 0, Items.Length: 0 } && ( await reader.ReadAsync( new( "group:9" ) ).ConfigureAwait( false ) ).Page.Total == 0,
                    "An offline search invented records" );
            } ).ConfigureAwait( false );

        await Test( "The Zotero desktop provider refuses malformed, disabled and vanished answers instead of returning records",
            async () =>
            {
                Check( await Failure( _ => ZoteroAnswer( "{ \"not\": \"a list\" }" ) ).ConfigureAwait( false ) == ReferenceProviderStatus.InvalidResponse && await Failure( _ => ZoteroAnswer( "[ { " ) ).ConfigureAwait( false ) == ReferenceProviderStatus.InvalidResponse,
                    "Malformed JSON was accepted" );
                Check( await Failure( _ => ZoteroAnswer( "Local API is not enabled", status: HttpStatusCode.Forbidden ) ).ConfigureAwait( false ) == ReferenceProviderStatus.Disabled, "A disabled API was not reported while reading" );
                Check( await Failure( _ => throw new HttpRequestException( "gone" ) ).ConfigureAwait( false ) == ReferenceProviderStatus.NotRunning, "A client that stopped was not reported while reading" );
                Check( await Failure( _ => ZoteroAnswer( "[]", 0 ) ).ConfigureAwait( false ) is null, "An empty library is an error" );
                return;

                async Task<ReferenceProviderStatus?> Failure( Func<HttpRequestMessage, HttpResponseMessage> answer )
                {
                    using var transport = new HttpMessageInvoker( new ScriptedTransport( answer ) );
                    try
                    {
                        await new ZoteroLocalProvider( transport ).ItemsAsync( new( "user:7001" ) ).ConfigureAwait( false );
                        return null;
                    }
                    catch ( ReferenceProviderException error )
                    {
                        return error.Status;
                    }
                }
            } ).ConfigureAwait( false );
    }
}
