using System.Globalization;
using System.Net;
using System.Text;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>
    /// Stands in for the Zotero web API so no test reaches the network. It answers keys/current, group listings, collections
    /// and pages of records the way the documented API does: 403 for an unknown key, <c>Total-Results</c> and
    /// <c>Link: rel="next"</c> on every listing, and group listings in pages of <see cref="ListingPage"/> whatever limit is
    /// asked for. <see cref="Override"/> replaces an answer and <see cref="Offline"/> makes every request fail to connect.
    /// </summary>
    private sealed class SimulatedZoteroWeb : HttpMessageHandler
    {
        internal const string ValidKey = "P9NiFoyLeZu2bZNvvuQPDWsd";
        internal const string AllGroupsKey = "AllGroups0000000000000001";
        internal const string NoAccessKey = "NoAccess00000000000000001";
        internal const int Records = 250;
        internal const int ListingPage = 2;

        internal sealed record Request( HttpMethod Method, Uri Address, string? Key, bool HasBody );

        internal List<Request> Requests { get; } = [];

        internal Func<HttpRequestMessage, HttpResponseMessage?>? Override { get; set; }

        internal bool Offline { get; set; }

        protected override Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken )
        {
            // A cancelled request never reaches the API, so it is not recorded as sent.
            if ( cancellationToken.IsCancellationRequested )
                return Task.FromCanceled<HttpResponseMessage>( cancellationToken );
            var sent = new Request( request.Method, request.RequestUri!, KeyOf( request ), request.Content is not null );
            Requests.Add( sent );
            return Offline ? Task.FromException<HttpResponseMessage>( new HttpRequestException( "No such host is known." ) )
                : Task.FromResult( Override?.Invoke( request ) ?? Answer( sent.Address, sent.Key ) );
        }

        /// <summary>The key a request carries in the API's header, or null.</summary>
        private static string? KeyOf( HttpRequestMessage request ) => request.Headers.TryGetValues( "Zotero-API-Key", out var keys ) ? keys.Single() : null;

        private static HttpResponseMessage Answer( Uri address, string? key )
        {
            if ( key is not ( ValidKey or AllGroupsKey or NoAccessKey ) )
                return ZoteroAnswer( "Invalid key", status: HttpStatusCode.Forbidden );
            var query = System.Web.HttpUtility.ParseQueryString( address.Query );
            var start = int.Parse( query[ "start" ] ?? "0", CultureInfo.InvariantCulture );
            var limit = int.Parse( query[ "limit" ] ?? "25", CultureInfo.InvariantCulture );
            return address.AbsolutePath switch
            {
                "/keys/current" => ZoteroAnswer( KeyDescription( key ) ),
                "/users/7001/groups" => Page( address, [ .. Groups.Select( group => $$"""{ "id": {{group.Id}}, "version": 1, "data": { "id": {{group.Id}}, "name": "{{group.Name}}" } }""" ) ], start, ListingPage ),
                "/groups/88/collections" => Page( address, [ """{ "key": "COLL0001", "data": { "key": "COLL0001", "name": "Novels" }, "meta": { "numItems": 3 } }""" ], start, limit ),
                "/users/7001/items" => Page( address, [ .. Enumerable.Range( 1, Records ).Select( number => Record( number, "user", 7001 ) ) ], start, limit ),
                "/groups/88/items" => Page( address, [ .. Enumerable.Range( 1, 3 ).Select( number => Record( number, "group", 88 ) ) ], start, limit ),
                _ => ZoteroAnswer( "Not found", status: HttpStatusCode.NotFound )
            };
        }

        private static readonly ( int Id, string Name )[] Groups = [ ( 88, "Seminar" ), ( 99, "Private" ), ( 120, "Archive" ) ];

        /// <summary>What keys/current says: the documented answer, which repeats the key itself.</summary>
        private static string KeyDescription( string key ) => key switch
        {
            AllGroupsKey => $$"""{ "key": "{{key}}", "userID": 7001, "username": "reader", "access": { "user": { "library": true }, "groups": { "all": { "library": true, "write": false } } } }""",
            NoAccessKey => $$"""{ "key": "{{key}}", "userID": 7001, "username": "reader", "access": { "user": { "library": false } } }""",
            _ => $$"""{ "key": "{{key}}", "userID": 7001, "username": "reader", "displayName": "Reader", "access": { "user": { "library": true, "files": true, "notes": true, "write": true }, "groups": { "88": { "library": true, "write": false }, "99": { "library": false } } } }"""
        };

        private static string Record( int number, string kind, int library ) => $$"""
            { "key": "REC{{number:00000}}", "version": {{number}}, "library": { "type": "{{kind}}", "id": {{library}}, "name": "Library" },
              "data": { "key": "REC{{number:00000}}", "itemType": "book", "title": "Record {{number}}", "date": "2001", "creators": [ { "creatorType": "author", "lastName": "Author {{number}}" } ] } }
            """;

        /// <summary>One page of <paramref name="entries"/> with the total and, while more follow, the API's next link.</summary>
        private static HttpResponseMessage Page( Uri address, string[] entries, int start, int limit )
        {
            var response = ZoteroAnswer( "[" + string.Join( ",", entries.Skip( start ).Take( limit ) ) + "]", entries.Length );
            if ( start + limit < entries.Length )
            {
                var next = new UriBuilder( address )
                {
                    Query = $"start={start + limit}&limit={limit}"
                };
                response.Headers.Add( "Link", $"<{next.Uri.AbsoluteUri}>; rel=\"next\", <{address.AbsoluteUri}>; rel=\"first\"" );
            }

            return response;
        }
    }

    /// <summary>A clock that moves only when the provider waits on it, recording every wait; a frozen clock never ends a wait.</summary>
    private sealed class SteppedClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new( 2026, 12, 4, 9, 0, 0, TimeSpan.Zero );

        internal List<TimeSpan> Waits { get; } = [];

        internal bool Frozen { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer( TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period )
        {
            var timer = new SteppedTimer( this, callback, state );
            timer.Change( dueTime, period );
            return timer;
        }

        private sealed class SteppedTimer( SteppedClock clock, TimerCallback callback, object? state ) : ITimer
        {
            public bool Change( TimeSpan dueTime, TimeSpan period )
            {
                if ( dueTime == Timeout.InfiniteTimeSpan )
                    return true;
                clock.Waits.Add( dueTime );
                if ( clock.Frozen )
                    return true;
                clock.Now += dueTime;
                ThreadPool.QueueUserWorkItem( _ => callback( state ) );
                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    /// <summary>A web provider with <see cref="Key"/> over a new simulated API and a stepped clock; disposing it closes the transport.</summary>
    private sealed class ZoteroWebFixture( string key = SimulatedZoteroWeb.ValidKey, ZoteroWebBackoff? backoff = null ) : IDisposable
    {
        internal SimulatedZoteroWeb Api { get; } = new();

        internal SteppedClock Clock { get; } = new();

        internal HttpMessageInvoker Transport => field ??= new( Api );

        internal ZoteroWebProvider Provider => field ??= new( Transport, key, backoff, Clock );

        public void Dispose() => Transport.Dispose();
    }

    /// <summary>The status a provider call ends with, or null when it succeeded.</summary>
    private static async Task<ReferenceProviderStatus?> ProviderFailure( Func<Task> read )
    {
        try
        {
            await read().ConfigureAwait( false );
            return null;
        }
        catch ( ReferenceProviderException error )
        {
            Check( !error.ToString().Contains( SimulatedZoteroWeb.ValidKey, StringComparison.Ordinal ), "A provider error repeats the key" );
            return error.Status;
        }
    }

    private async Task ZoteroWebProviderChecks()
    {
        // Issue #385 (personal and authorized group libraries, pagination): the web provider must list only what the key may
        // read and page through listings and records as the documented API pages them, or a reader sees libraries it
        // cannot open or loses records past the first page.
        await Test( "The Zotero web provider lists the owner's and the authorized group libraries, follows paging links only on the API and reads pages of records with Zotero identities",
            async () =>
            {
                using var web = new ZoteroWebFixture();
                var ( provider, api ) = ( web.Provider, web.Api );
                Check( api.Requests.Count == 0, "Creating the provider sent a request" );
                Check( await provider.CheckAsync().ConfigureAwait( false ) == new ReferenceProviderState( ReferenceProviderStatus.Connected, "user:7001" ) && provider.AccountName == "reader", "A valid key is not connected to its account" );

                var libraries = await provider.LibrariesAsync().ConfigureAwait( false );
                Check( libraries.Select( library => ( library.Id, library.Name, library.Group ) ).SequenceEqual( [ ( "user:7001", Vipl.BookProof.Core.Localization.ErrorText.ReferenceProviderOwnLibrary, false ), ( "group:88", "Seminar", true ) ] ),
                    "The libraries are not the owner's and the one authorized group: " + string.Join( ", ", libraries ) );
                Check( api.Requests.Count( request => request.Address.AbsolutePath == "/users/7001/groups" ) == 2, "The group listing was not followed to its second page" );

                using var everyGroup = new ZoteroWebFixture( SimulatedZoteroWeb.AllGroupsKey );
                Check( ( await everyGroup.Provider.LibrariesAsync().ConfigureAwait( false ) ).Select( library => library.Id ).SequenceEqual( [ "user:7001", "group:88", "group:99", "group:120" ] ), "A key for all groups does not list every group" );

                // A paging link to another address is not followed, so the key never leaves the API.
                using var redirected = new ZoteroWebFixture( SimulatedZoteroWeb.AllGroupsKey );
                redirected.Api.Override = request => request.RequestUri!.AbsolutePath == "/users/7001/groups"
                    ? WithLink( ZoteroAnswer( """[ { "id": 88, "data": { "name": "Seminar" } } ]""", 3 ), "https://elsewhere.example/users/7001/groups?start=1" ) : null;
                Check( ( await redirected.Provider.LibrariesAsync().ConfigureAwait( false ) ).Length == 2 && redirected.Api.Requests.All( request => request.Address.Host == "api.zotero.org" ), "A paging link to another host was followed" );

                var page = await provider.ItemsAsync( new( "user:7001", Search: " Record & co ", Start: 100, Limit: 50 ) ).ConfigureAwait( false );
                var asked = api.Requests[ ^ 1 ].Address;
                Check( asked.AbsolutePath == "/users/7001/items" && AsksForPage( asked, "start=100&limit=50", "q=Record%20%26%20co" ),
                    "The page, the escaped search or the bibliographic filter were not requested from the owner's library: " + asked );
                Check( page is { Total: SimulatedZoteroWeb.Records, Start: 100, Items.Length: 50 } && page.Items[ 0 ].Key == new BibliographicKey( "zotero", "user:7001", "REC00101" ) && page.Items[ 0 ].Version == "101",
                    "The page does not hold the records with their Zotero identity and version" );
                var group = await provider.ItemsAsync( new( "group:88" ) ).ConfigureAwait( false );
                Check( group.Items.Select( item => item.Key.Library ).Distinct().SequenceEqual( [ "group:88" ] ) && api.Requests[ ^ 1 ].Address.AbsolutePath == "/groups/88/items",
                    "A group's records were not read from the group" );
                Check( ( await provider.CollectionsAsync( "group:88" ).ConfigureAwait( false ) ).Single() == new ReferenceCollection( "group:88", "COLL0001", "Novels", null, 3 ), "A group's collections were not read" );

                // Every request is a GET to the API that carries the key only in its header and sends no body, so no book text is uploaded.
                Check( api.Requests.All( request => request.Method == HttpMethod.Get && request is { Address: { Scheme: "https", Host: "api.zotero.org" }, HasBody: false, Key: SimulatedZoteroWeb.ValidKey } && !request.Address.AbsoluteUri.Contains( SimulatedZoteroWeb.ValidKey, StringComparison.Ordinal ) ),
                    "A request was not a bodiless GET to the API with the key in its header only" );
            } ).ConfigureAwait( false );

        // Issue #385 (bounded page size and item count limits): a page larger than the API's or beyond the readable
        // records is refused before anything is sent, and an implausible total is capped so paging ends.
        await Test( "The Zotero web provider refuses oversized and out-of-range pages, caps totals and refuses malformed keys without repeating them",
            async () =>
            {
                using var web = new ZoteroWebFixture();
                var provider = web.Provider;
                Check( await RefusedAsync<ArgumentOutOfRangeException>( () => provider.ItemsAsync( new( "user:7001", Limit: ReferenceQuery.MaximumPage + 1 ) ) ).ConfigureAwait( false )
                       && await RefusedAsync<ArgumentOutOfRangeException>( () => provider.ItemsAsync( new( "user:7001", Start: ZoteroWebProvider.MaximumRecords ) ) ).ConfigureAwait( false )
                       && await RefusedAsync<ArgumentException>( () => provider.ItemsAsync( new( "elsewhere:1" ) ) ).ConfigureAwait( false ) && web.Api.Requests.Count == 0,
                    "An oversized, out-of-range or unknown page was requested" );
                web.Api.Override = _ => ZoteroAnswer( "[]", int.MaxValue );
                Check( ( await provider.ItemsAsync( new( "user:7001" ) ).ConfigureAwait( false ) ).Total == ZoteroWebProvider.MaximumRecords, "An implausible total was not capped" );

                using var other = new HttpMessageInvoker( new SimulatedZoteroWeb() );
                foreach ( var malformed in new[]
                         {
                             "", "key with spaces", "line\r\nX-Injected: 1", new string( 'a', 65 ), "ключ"
                         } )
                {
                    try
                    {
                        _ = new ZoteroWebProvider( other, malformed );
                        Check( false, "A malformed key was accepted" );
                    }
                    catch ( ArgumentException error )
                    {
                        Check( malformed.Length == 0 || !error.Message.Contains( malformed, StringComparison.Ordinal ), "The refusal repeats the malformed key" );
                    }
                }

                Check( ZoteroWebProvider.IsWellFormedKey( SimulatedZoteroWeb.ValidKey ) && !ZoteroWebProvider.IsWellFormedKey( null ), "A real key form is refused" );
                web.Api.Override = request => request.RequestUri!.AbsolutePath == "/keys/current" ? ZoteroAnswer( "{ \"userID\": 7001, \"access\": " + new string( '[', 64 ) + new string( ']', 64 ) + " }" ) : null;
                Check( ( await new ZoteroWebProvider( web.Transport, SimulatedZoteroWeb.ValidKey ).CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.InvalidResponse, "A key description nested too deeply was not refused as invalid" );
                web.Api.Override = request => request.RequestUri!.AbsolutePath == "/keys/current" ? ZoteroAnswer( "{ \"userID\": " ) : null;
                Check( ( await new ZoteroWebProvider( web.Transport, SimulatedZoteroWeb.ValidKey ).CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.InvalidResponse, "A malformed key description was not refused as invalid" );
            } ).ConfigureAwait( false );

        // Issue #385 (401/403, key not retried silently): a key the API refuses is reported truthfully and never sent
        // again, so a revoked key cannot keep hitting the API behind the reader's back.
        await Test( "The Zotero web provider reports a refused or useless key as unauthorized and never sends it again",
            async () =>
            {
                using var wrongKey = new ZoteroWebFixture( "Wrong000000000000000000A" );
                var ( wrong, wrongApi ) = ( wrongKey.Provider, wrongKey.Api );
                Check( ( await wrong.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Unauthorized && wrongApi.Requests.Count == 1, "A refused key is not reported as unauthorized" );
                Check( await ProviderFailure( () => wrong.LibrariesAsync() ).ConfigureAwait( false ) == ReferenceProviderStatus.Unauthorized && await ProviderFailure( () => wrong.ItemsAsync( new( "user:7001" ) ) ).ConfigureAwait( false ) == ReferenceProviderStatus.Unauthorized
                    && ( await wrong.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Unauthorized && wrongApi.Requests.Count == 1,
                    "A refused key was sent again" );

                using var useless = new ZoteroWebFixture( SimulatedZoteroWeb.NoAccessKey );
                Check( ( await useless.Provider.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Unauthorized && await ProviderFailure( () => useless.Provider.LibrariesAsync() ).ConfigureAwait( false ) == ReferenceProviderStatus.Unauthorized
                    && useless.Api.Requests.Count == 1,
                    "A key that may read no library is connected or asked again" );

                using var revokedKey = new ZoteroWebFixture();
                var ( revoked, revokedApi ) = ( revokedKey.Provider, revokedKey.Api );
                Check( ( await revoked.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Connected );
                revokedApi.Override = _ => ZoteroAnswer( "Forbidden", status: HttpStatusCode.Unauthorized );
                Check( await ProviderFailure( () => revoked.ItemsAsync( new( "user:7001" ) ) ).ConfigureAwait( false ) == ReferenceProviderStatus.Unauthorized, "A revoked key is not reported while reading" );
                var sent = revokedApi.Requests.Count;
                revokedApi.Override = null;
                Check( ( await revoked.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Unauthorized && revokedApi.Requests.Count == sent, "A revoked key was retried silently" );
            } ).ConfigureAwait( false );

        // Issue #385 (429/503 with Retry-After/Backoff and a named bounded backoff policy): the provider waits what the API
        // asks within the policy, asks again a bounded number of times and sends nothing while a longer wait lasts.
        await Test( "The Zotero web provider waits out Retry-After and Backoff within its policy, retries a bounded number of times and sends nothing during a longer wait",
            async () =>
            {
                using var web = new ZoteroWebFixture();
                var ( provider, api, clock ) = ( web.Provider, web.Api, web.Clock );
                var overloaded = 1;
                api.Override = _ => overloaded -- > 0 ? WithRetryAfter( ZoteroAnswer( "Too many requests", status: HttpStatusCode.TooManyRequests ), 3 ) : null;
                Check( ( await provider.ItemsAsync( new( "user:7001" ) ).ConfigureAwait( false ) ).Items.Length == ReferenceQuery.MaximumPage && clock.Waits.SequenceEqual( [ TimeSpan.FromSeconds( 3 ) ] ) && api.Requests.Count == 2,
                    "A 429 with Retry-After was not waited out and asked once more: " + string.Join( ", ", clock.Waits ) );

                // Without a named wait the policy's first wait doubles; after its retries the API counts as throttled.
                clock.Waits.Clear();
                api.Requests.Clear();
                api.Override = _ => ZoteroAnswer( "Service unavailable", status: HttpStatusCode.ServiceUnavailable );
                Check( await ProviderFailure( () => provider.ItemsAsync( new( "user:7001" ) ) ).ConfigureAwait( false ) == ReferenceProviderStatus.Throttled
                       && clock.Waits.SequenceEqual( [ ZoteroWebBackoff.Default.FirstWait, ZoteroWebBackoff.Default.FirstWait * 2 ] ) && api.Requests.Count == ZoteroWebBackoff.Default.MaximumRetries + 1,
                    "A lasting 503 was not retried within the policy: " + string.Join( ", ", clock.Waits ) );

                // A wait longer than the policy is not waited and nothing is sent until it has passed.
                clock.Waits.Clear();
                api.Requests.Clear();
                clock.Now += TimeSpan.FromMinutes( 1 );
                api.Override = _ => WithRetryAfter( ZoteroAnswer( "Too many requests", status: HttpStatusCode.TooManyRequests ), 600 );
                Check( await ProviderFailure( () => provider.ItemsAsync( new( "user:7001" ) ) ).ConfigureAwait( false ) == ReferenceProviderStatus.Throttled && clock.Waits.Count == 0 && api.Requests.Count == 1,
                    "A long Retry-After was waited or retried" );
                api.Override = null;
                Check( ( await provider.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Throttled && api.Requests.Count == 1, "A request was sent during the API's wait" );
                clock.Now += TimeSpan.FromSeconds( 601 );
                Check( ( await provider.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Connected && api.Requests.Count == 2, "The API was not asked again after its wait" );

                // Backoff on a successful answer delays the next request by that many seconds.
                clock.Waits.Clear();
                api.Override = request => request.RequestUri!.AbsolutePath == "/keys/current" ? WithHeader( ZoteroAnswer( """{ "userID": 7001, "access": { "user": { "library": true } } }""" ), "Backoff", "5" ) : null;
                Check( ( await provider.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Connected && clock.Waits.Count == 0, "A successful answer with Backoff was not accepted" );
                await provider.ItemsAsync( new( "user:7001" ) ).ConfigureAwait( false );
                Check( clock.Waits.SequenceEqual( [ TimeSpan.FromSeconds( 5 ) ] ), "The Backoff of the previous answer was not waited: " + string.Join( ", ", clock.Waits ) );

                using var strict = new ZoteroWebFixture( backoff: new( TimeSpan.FromSeconds( 1 ), 0, TimeSpan.FromSeconds( 1 ) ) );
                strict.Api.Override = _ => ZoteroAnswer( "Busy", status: HttpStatusCode.ServiceUnavailable );
                Check( ( await strict.Provider.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.Throttled && strict.Api.Requests.Count == 1, "A policy without retries asked again" );
            } ).ConfigureAwait( false );

        // Issue #385 (offline/network errors, cached records stay usable; cancellation): an unreachable API is reported as
        // such, the records read earlier stay searchable, records in the project stay editable, and cancellation is not
        // mistaken for being offline.
        await Test( "An unreachable or refusing Zotero web API leaves the records read earlier searchable and the project's records usable, and cancellation stays cancellation",
            async () =>
            {
                using var web = new ZoteroWebFixture();
                var reader = new ReferenceLibraryReader( web.Provider );
                var api = web.Api;
                var live = await reader.ReadAsync( new( "user:7001" ) ).ConfigureAwait( false );
                Check( live is { Offline: false, Status: ReferenceProviderStatus.Connected, Page.Items.Length: ReferenceQuery.MaximumPage }, "A live page was not returned" );

                api.Offline = true;
                Check( ( await web.Provider.CheckAsync().ConfigureAwait( false ) ).Status == ReferenceProviderStatus.NotRunning, "An unreachable API is not reported as not answering" );
                var offline = await reader.ReadAsync( new( "user:7001", Search: "Record 42" ) ).ConfigureAwait( false );
                Check( offline is { Offline: true, Status: ReferenceProviderStatus.NotRunning } && offline.Page.Items.Single().Key.Item == "REC00042", "The records read earlier are not searchable offline" );
                Check( ( await reader.ReadAsync( new( "user:7001", Search: "Record 142" ) ).ConfigureAwait( false ) ).Page.Total == 0, "An offline search invented a record that was never read" );

                var citations = new ReferenceImport( [ .. live.Page.Items.Take( 2 ) ], 0 ).Preview( new() ).Apply( new() );
                citations.Validate();
                Check( citations.Items.Length == 2 && citations.Items.All( item => item.Key.Provider == "zotero" ), "Records read before going offline cannot be added to the project" );

                api.Offline = false;
                api.Override = _ => ZoteroAnswer( "Forbidden", status: HttpStatusCode.Forbidden );
                var refused = await reader.ReadAsync( new( "user:7001" ) ).ConfigureAwait( false );
                Check( refused is { Offline: true, Status: ReferenceProviderStatus.Unauthorized } && refused.Page.Items.SequenceEqual( live.Page.Items ), "A refused key does not leave the records read earlier available" );

                using var waited = new ZoteroWebFixture();
                var ( fresh, freshApi, freshClock ) = ( waited.Provider, waited.Api, waited.Clock );
                using var cancelled = new CancellationTokenSource();
                await cancelled.CancelAsync().ConfigureAwait( false );
                Check( await RefusedAsync<OperationCanceledException>( () => fresh.ItemsAsync( new( "user:7001" ), cancelled.Token ) ).ConfigureAwait( false ), "A cancelled read was not cancelled" );
                freshClock.Frozen = true;
                freshApi.Override = _ => WithRetryAfter( ZoteroAnswer( "Too many requests", status: HttpStatusCode.TooManyRequests ), 2 );
                using var waiting = new CancellationTokenSource();
                var read = fresh.ItemsAsync( new( "user:7001" ), waiting.Token );
                for ( var spin = 0; spin < 200 && freshClock.Waits.Count == 0; spin ++ )
                {
                    await Task.Delay( 5 ).ConfigureAwait( false );
                }

                await waiting.CancelAsync().ConfigureAwait( false );
                Check( await RefusedAsync<OperationCanceledException>( () => read ).ConfigureAwait( false ) && freshApi.Requests.Count == 1, "Cancelling during a backoff wait did not cancel the read" );
            } ).ConfigureAwait( false );

        // Issue #385 (identity namespacing, merge only when provably the same item): the web and desktop providers name an
        // item by Zotero's library and item key, so the same item read from either is one record, while records of other
        // libraries or imported files are never merged with it by title or creator.
        await Test( "A Zotero item read from the web API is the desktop provider's record for the same library and key, and never merges with another library or an imported file",
            async () =>
            {
                using var desktopTransport = new HttpMessageInvoker( new ScriptedTransport( _ => ZoteroAnswer( ZoteroItemsPage, 4 ) ) );
                var desktop = await new ZoteroLocalProvider( desktopTransport ).ItemsAsync( new( "user:7001" ) ).ConfigureAwait( false );
                using var fixture = new ZoteroWebFixture();
                fixture.Api.Override = _ => ZoteroAnswer( ZoteroItemsPage, 4 );
                var web = await fixture.Provider.ItemsAsync( new( "user:7001" ) ).ConfigureAwait( false );
                Check( web.Items.SequenceEqual( desktop.Items ) && web.Items[ 0 ].Key == new BibliographicKey( "zotero", "user:7001", "KANT1781" ), "The web API and the desktop name the same items differently" );

                var project = new ReferenceImport( [ desktop.Items[ 0 ] ], 0 ).Preview( new() ).Apply( new() );
                var same = new ReferenceImport( [ web.Items[ 0 ] ], 0 ).Preview( project );
                Check( same is { Added.Length: 0, Duplicates: 1, Conflicts: 0 }, "The same item read from the web API was added twice" );

                var otherLibrary = web.Items[ 0 ] with
                {
                    Key = web.Items[ 0 ].Key with
                    {
                        Library = "group:88"
                    }
                };
                var imported = ReferenceImport.Parse( "kant.bib", "file", Encoding.UTF8.GetBytes( "@book{KANT1781, title = {Kritik der reinen Vernunft}, author = {Kant, Immanuel}, year = {1781}}" ) );
                var distinct = new ReferenceImport( [ otherLibrary, .. imported.Items ], 0 ).Preview( project );
                Check( distinct is { Added.Length: 2, Duplicates: 0, Conflicts: 0 } && distinct.Added.Select( item => item.Key.Provider ).SequenceEqual( [ "zotero", "bibtex" ] ),
                    "An item of another library or an imported file with the same title merged with the Zotero record" );

                var newer = new ReferenceImport( [ web.Items[ 0 ] with
                {
                    Version = "99"
                } ], 0 ).Preview( project );
                Check( newer is { Added.Length: 0, Conflicts: 1 }, "A newer version of the same item overwrote the project's snapshot instead of waiting for Refresh" );
            } ).ConfigureAwait( false );

        // Issue #385 (never write the key to the project, EPUB or logs): records read with a key carry no trace of it, so
        // a saved project or an exported book cannot disclose the reader's credential.
        await Test( "Records read with a Zotero web API key leave no trace of the key in the saved project or the exported book",
            async () =>
            {
                using var web = new ZoteroWebFixture();
                var page = await web.Provider.ItemsAsync( new( "user:7001", Limit: 3 ) ).ConfigureAwait( false );
                var project = new ReviewProject
                {
                    After = await CitationBook().ConfigureAwait( false )
                };
                var session = new EditingSession( project );
                session.ChangeCitations( project.Citations, new ReferenceImport( page.Items, 0 ).Preview( project.Citations ).Apply( project.Citations ) );
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var key = Encoding.UTF8.GetBytes( SimulatedZoteroWeb.ValidKey );
                    bool Carries( byte[] archive )
                    {
                        using var zip = new ZipArchive( new MemoryStream( archive ), ZipArchiveMode.Read );
                        return archive.AsSpan().IndexOf( key ) >= 0 || zip.Entries.Any( entry =>
                        {
                            using var content = entry.Open();
                            using var copy = new MemoryStream();
                            content.CopyTo( copy );
                            return copy.ToArray().AsSpan().IndexOf( key ) >= 0;
                        } );
                    }

                    var saved = await File.ReadAllBytesAsync( path ).ConfigureAwait( false );
                    Check( ( await ReviewProject.LoadAsync( path ).ConfigureAwait( false ) ).Citations.Items.Length == 3, "The project did not keep the records" );
                    Check( !Carries( saved ) && !Carries( await project.After!.ExportBytesAsync().ConfigureAwait( false ) ), "The saved project or the exported book carries the key" );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
    }

    private static HttpResponseMessage WithHeader( HttpResponseMessage response, string name, string value )
    {
        response.Headers.Add( name, value );
        return response;
    }

    private static HttpResponseMessage WithLink( HttpResponseMessage response, string next ) => WithHeader( response, "Link", $"<{next}>; rel=\"next\"" );

    private static HttpResponseMessage WithRetryAfter( HttpResponseMessage response, int seconds ) => WithHeader( response, "Retry-After", seconds.ToString( CultureInfo.InvariantCulture ) );
}
