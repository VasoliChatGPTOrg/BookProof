using System.Net;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #385. Both transports must trim and escape the query without losing the requested page.
    private static Task<ReferencePage> SearchPageAtOffset100Async( IReferenceProvider provider, string search ) =>
        provider.ItemsAsync( new( "user:7001", Search: search, Start: 100, Limit: 50 ), ct: TestContext.Current.CancellationToken );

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
    private static HttpResponseMessage ZoteroAnswer( string body, int? total = null, HttpStatusCode status = HttpStatusCode.OK, string version = "3" ) => ZoteroTestResponse.Create( body, status, total, version, "desk-1" );
    /// <summary>Whether a Zotero API request asked for <paramref name = "page"/> of <paramref name = "search"/> over bibliographic records only.</summary>
    private static bool AsksForPage( Uri asked, string page, string search ) => asked.Query.Contains( page, StringComparison.Ordinal )
        && asked.Query.Contains( search, StringComparison.Ordinal )
        && asked.Query.Contains( "itemType=-attachment&itemType=-note&itemType=-annotation", StringComparison.Ordinal );
    /// <summary>Whether <paramref name = "action"/> ends with <typeparamref name = "TError"/> (or a kind of it).</summary>
    private static async Task<bool> RefusedAsync<TError>( Func<Task> action )
        where TError : Exception
    {
        try
        {
            await action();
            return false;
        }
        catch ( TError )
        {
            return true;
        }
    }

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
                      "publisher": "Hartknoch", "place": "Riga", "series": "Philosophische Bibliothek", "seriesNumber": "505", "url": "https://example.org/kant", "accessDate": "2024-01-02T09:30:00Z",
                      "ISBN": "978-3-16-148410-0", "creators": [ { "creatorType": "author", "firstName": "Immanuel", "lastName": "Kant" }, { "creatorType": "editor", "name": "Akademie der Wissenschaften" } ] } },
          { "key": "ANDR1945", "version": 42, "library": { "type": "group", "id": 88, "name": "Seminar" },
            "data": { "key": "ANDR1945", "itemType": "bookSection", "title": "Проклета авлија", "date": "1954", "bookTitle": "Сабрана дела", "volume": "4", "pages": "7-130",
                      "creators": [ { "creatorType": "author", "firstName": "Иво", "lastName": "Андрић" }, { "creatorType": "", "lastName": "Nameless" } ] } },
          { "key": "NOTE0001", "version": 43, "library": { "type": "user", "id": 7001 }, "data": { "itemType": "note", "note": "<p>not a work</p>" } },
          { "version": 44, "data": { "itemType": "book", "title": "No key" } }
        ]
        """;

    [ Fact( DisplayName = "The Zotero desktop provider reports running, disabled, unsupported, absent and invalid clients from their real answers" ) ]
    public async Task ReportsDesktopStatus()
    {
        var running = await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : ZoteroAnswer( "Nothing to see here." ) );
        Assert.True( running == new ReferenceProviderState( ReferenceProviderStatus.Connected, "desk-1" ), "A running client with the local API is not connected: " + running );
        Assert.True( ( await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : ZoteroAnswer( "Local API is not enabled", status: HttpStatusCode.Forbidden ) ) ).Status == ReferenceProviderStatus.Disabled, "A client that refuses other applications is not reported as disabled" );
        Assert.True( ( await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : ZoteroAnswer( "", version: "4" ) ) ).Status == ReferenceProviderStatus.Unsupported, "Another API version is not reported as unsupported" );
        Assert.True( ( await State( _ => throw new HttpRequestException( "Connection refused" ) ) ).Status == ReferenceProviderStatus.NotRunning, "A refused connection is not reported as not running" );
        Assert.True( ( await State( _ => new( HttpStatusCode.NotFound ) ) ).Status == ReferenceProviderStatus.InvalidResponse, "Another program on the port is not reported as an invalid response" );
        Assert.True( ( await State( request => Ping( request ) ? new( HttpStatusCode.OK ) : new( HttpStatusCode.OK )
        {
            Content = new StringContent( "<html/>" )
        } ) ).Status == ReferenceProviderStatus.InvalidResponse,
            "An answer without the API headers is not reported as invalid" );
        using var remote = new HttpMessageInvoker( new ScriptedTransport( _ => new( HttpStatusCode.OK ) ) );
        Assert.True( Throws<ArgumentException>( () => _ = new ZoteroLocalProvider( remote, new( "http://zotero.example/" ) ) )
            && Throws<ArgumentException>( () => _ = new ZoteroLocalProvider( remote, new( "https://127.0.0.1:23119/" ) ) ),
            "A provider was created for an address that is not plain loopback" );
        return;
        async Task<ReferenceProviderState> State( Func<HttpRequestMessage, HttpResponseMessage> answer )
        {
            using var transport = new HttpMessageInvoker( new ScriptedTransport( answer ) );
            return await new ZoteroLocalProvider( transport ).CheckAsync( ct: TestContext.Current.CancellationToken );
        }

        static bool Ping( HttpRequestMessage request ) => request.RequestUri!.AbsolutePath == "/connector/ping";
    }

    // Issue #384 (Zotero Desktop through its local API): the provider reads libraries, collections and pages of records
    // with stable identities, never writes and accepts only loopback addresses.
    [ Fact( DisplayName = "The Zotero desktop provider reads libraries, collections and pages of records with stable identities, without writing and only on loopback" ) ]
    public async Task ReadsDesktopLibrary()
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
        var libraries = await provider.LibrariesAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( libraries.Select( library => ( library.Id, library.Group ) ).SequenceEqual( [ ( "user:7001", false ), ( "group:88", true ) ] )
            && libraries[ 1 ].Name == "Seminar",
            "The libraries are not the reader's own under its account ID and the group: " + string.Join( ", ", libraries ) );
        var collections = await provider.CollectionsAsync( "group:88", ct: TestContext.Current.CancellationToken );
        Assert.True( collections.SequenceEqual( [ new( "group:88", "COLL0001", "Novels", null, 12 ), new( "group:88", "COLL0002", "Short", "COLL0001", 0 ) ] ), "The collections were not read with their parents and counts" );
        var page = await SearchPageAtOffset100Async( provider, " Kant & co " );
        var asked = handler.Requests[ ^ 1 ];
        Assert.True( AsksForPage( asked, "start=100&limit=50", "q=Kant%20%26%20co" ), "The page, the escaped search or the bibliographic filter were not requested: " + asked.Query );
        Assert.True( page is { Total: 250, Start: 100, Skipped: 2 }
            && page.Items.Select( item => item.Key ).SequenceEqual( [ new( "zotero", "user:7001", "KANT1781" ), new( "zotero", "group:88", "ANDR1945" ) ] ),
            "The page does not hold the two works with their provider, library and item identity" );
        var kant = page.Items[ 0 ];
        Assert.True( kant is { Version: "41", Metadata: { Type: "book", Title: "Kritik der reinen Vernunft", Date: "1781", Edition: "1", Language: "de", Isbn: "978-3-16-148410-0" } }
            && kant.Metadata.Creators.SequenceEqual( [ new( "author", "Kant", "Immanuel" ), new( "editor", Literal: "Akademie der Wissenschaften" ) ] ),
            "The book's metadata snapshot is incomplete" );
        // #428, pillar 4: without the publication details no style could write a complete bibliography from a complete Zotero record.
        Assert.True( kant.Metadata is { Publisher: "Hartknoch", PublisherPlace: "Riga", Series: "Philosophische Bibliothek", SeriesNumber: "505", Url: "https://example.org/kant", AccessDate: "2024-01-02" }
            && page.Items[ 1 ].Metadata is { Volume: "4", Pages: "7-130", Publisher: null },
            "The publication details of the records were not read" );
        Assert.True( page.Items[ 1 ].Metadata is { Type: "chapter", Title: "Проклета авлија", Container: "Сабрана дела" }
            && page.Items[ 1 ].Metadata.Creators.Single() == new BibliographicCreator( "author", "Андрић", "Иво" ),
            "Non-Latin metadata, the CSL type or the container were not kept, or a creator without a role was" );
        new CitationLibrary
        {
            Items = page.Items
        }.Validate();
        var inCollection = await provider.ItemsAsync( new( "group:88", "COLL0001" ), ct: TestContext.Current.CancellationToken );
        Assert.True( inCollection.Items.Length == 2
            && handler.Requests[ ^ 1 ].AbsolutePath == "/api/groups/88/collections/COLL0001/items", "A collection was not read through its own path" );
        Assert.True( handler.Requests.All( uri => uri is { IsLoopback: true, Scheme: "http" } ), "A request left the loopback address" );
        Assert.True( await RefusedAsync<ArgumentException>( () => provider.CollectionsAsync( "elsewhere:1", ct: TestContext.Current.CancellationToken ) )
            && await RefusedAsync<ArgumentOutOfRangeException>( () => provider.ItemsAsync( new( "user:7001", Limit: 101 ), ct: TestContext.Current.CancellationToken ) ),
            "An unknown library or an oversized page was requested" );
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.True( await RefusedAsync<OperationCanceledException>( () => provider.ItemsAsync( new( "user:7001" ), cancelled.Token ) ), "A cancelled read was not cancelled" );
    }

    [ Fact( DisplayName = "A library reader returns live pages and, when the client stops answering, only records it read earlier, marked offline" ) ]
    public async Task RetainsOfflinePages()
    {
        var running = true;
        using var transport = new HttpMessageInvoker( new ScriptedTransport( _ => running ? ZoteroAnswer( ZoteroItemsPage, 4 ) : throw new HttpRequestException( "gone" ) ) );
        var reader = new ReferenceLibraryReader( new ZoteroLocalProvider( transport ) );
        var live = await reader.ReadAsync( new( "user:7001", Search: "  " ), ct: TestContext.Current.CancellationToken );
        Assert.True( live is { Offline: false, Page.Items.Length: 2 }, "A live page was not returned" );
        running = false;
        var same = await reader.ReadAsync( new( "user:7001" ), ct: TestContext.Current.CancellationToken );
        Assert.True( same.Offline && same.Page.Items.SequenceEqual( live.Page.Items ), "The page read earlier is not offered offline" );
        var searched = await reader.ReadAsync( new( "user:7001", Search: "андрић авлија" ), ct: TestContext.Current.CancellationToken );
        Assert.True( searched is { Offline: true, Page.Total: 1 }
            && searched.Page.Items.Single().Key.Item == "ANDR1945", "An offline search does not match remembered non-Latin creators and titles" );
        var isbn = await reader.ReadAsync( new( "user:7001", Search: "978-3-16" ), ct: TestContext.Current.CancellationToken );
        Assert.Equal( "KANT1781", Assert.Single( isbn.Page.Items ).Key.Item );
        var byYear = await reader.ReadAsync( new( "user:7001", Search: "1781 kant" ), ct: TestContext.Current.CancellationToken );
        Assert.Equal( 1, byYear.Page.Total );
        Assert.True( ( await reader.ReadAsync( new( "user:7001", Search: "Hegel" ), ct: TestContext.Current.CancellationToken ) ).Page is { Total: 0, Items.Length: 0 }
            && ( await reader.ReadAsync( new( "group:9" ), ct: TestContext.Current.CancellationToken ) ).Page.Total == 0,
            "An offline search invented records" );
    }

    [ Fact( DisplayName = "The Zotero desktop provider refuses malformed, disabled and vanished answers instead of returning records" ) ]
    public async Task RejectsInvalidResponses()
    {
        Assert.True( await Failure( _ => ZoteroAnswer( "{ \"not\": \"a list\" }" ) ) == ReferenceProviderStatus.InvalidResponse
            && await Failure( _ => ZoteroAnswer( "[ { " ) ) == ReferenceProviderStatus.InvalidResponse, "Malformed JSON was accepted" );
        Assert.True( await Failure( _ => ZoteroAnswer( "Local API is not enabled", status: HttpStatusCode.Forbidden ) ) == ReferenceProviderStatus.Disabled, "A disabled API was not reported while reading" );
        Assert.True( await Failure( _ => throw new HttpRequestException( "gone" ) ) == ReferenceProviderStatus.NotRunning, "A client that stopped was not reported while reading" );
        Assert.True( await Failure( _ => ZoteroAnswer( "[]", 0 ) ) is null, "An empty library is an error" );
        return;
        async Task<ReferenceProviderStatus?> Failure( Func<HttpRequestMessage, HttpResponseMessage> answer )
        {
            using var transport = new HttpMessageInvoker( new ScriptedTransport( answer ) );
            try
            {
                await new ZoteroLocalProvider( transport ).ItemsAsync( new( "user:7001" ), ct: TestContext.Current.CancellationToken );
                return null;
            }
            catch ( ReferenceProviderException error )
            {
                return error.Status;
            }
        }
    }
}
