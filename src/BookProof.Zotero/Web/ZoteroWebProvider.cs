using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Vipl.BookProof.Zotero.Localization;

namespace Vipl.BookProof.Zotero;

/// <summary>
/// How long the Zotero web API may make the provider wait. A <c>Backoff</c> or <c>Retry-After</c> answer up to
/// <paramref name="MaximumWait"/> is waited out; an overloaded answer (429 or 503) is asked again at most
/// <paramref name="MaximumRetries"/> times, after <paramref name="FirstWait"/> doubled each time when the API names no wait.
/// A longer wait is not waited: the provider reports <see cref="ReferenceProviderStatus.Throttled"/> and sends nothing until it ends.
/// </summary>
public sealed record ZoteroWebBackoff( TimeSpan MaximumWait, int MaximumRetries, TimeSpan FirstWait )
{
    /// <summary>Waits at most 30 seconds at a time and asks an overloaded API at most twice more, starting after 2 seconds.</summary>
    public static ZoteroWebBackoff Default { get; } = new( TimeSpan.FromSeconds( 30 ), 2, TimeSpan.FromSeconds( 2 ) );
}

/// <summary>
/// Reads the libraries an API key of the Zotero web API (version 3) may read: the owner's library and the group
/// libraries the key is authorized for. It only sends GET requests to <see cref="Endpoint"/>, sends the key only in the
/// request header (never in an address, a message or an exception), follows the API's paging and wait instructions
/// within named bounds, and stops using a key the API refused. Records carry the identity the desktop provider reports
/// for the same item (<c>zotero</c>, <c>user:ID</c> or <c>group:ID</c>, item key), so an item read from either is the
/// same record and no other item is ever taken for it.
/// </summary>
public sealed partial class ZoteroWebProvider : IReferenceProvider
{
    /// <summary>The Zotero web API; requests go nowhere else, and a paging link to another address is not followed.</summary>
    private static readonly Uri Endpoint = new( "https://api.zotero.org/" );

    /// <summary>How long one request may take before the API counts as not answering.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds( 30 );

    /// <summary>The most group libraries listed for one key.</summary>
    private const int MaximumGroups = 500;

    /// <summary>The most collections listed for one library.</summary>
    private const int MaximumCollections = 5000;

    /// <summary>The most records of one result that can be paged through; a page beyond it is refused and totals are capped at it.</summary>
    public const int MaximumRecords = 100_000;

    /// <summary>The longest key accepted; keys the API issues are 24 letters and digits.</summary>
    private const int MaximumKeyLength = 64;

    /// <summary>The longest wait read from a header, so a malformed number cannot overflow the clock.</summary>
    private static readonly TimeSpan LongestHeaderWait = TimeSpan.FromDays( 1 );

    private const string KeyHeader = "Zotero-API-Key";
    private const string BackoffHeader = "Backoff";
    private const string KeyPath = "keys/current";
    private const string AllGroups = "all";

    private readonly HttpMessageInvoker _transport;
    private readonly KeyValuePair<string, string>[] _authorization;
    private readonly ZoteroWebBackoff _backoff;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;
    private bool _refused;
    private ZoteroKeyAnswer? _account;

    /// <summary>
    /// A provider that reads with <paramref name="apiKey"/> through <paramref name="transport"/>. Nothing is sent until a
    /// method is called. A key that is not letters and digits is refused without being sent or repeated in the error.
    /// </summary>
    public ZoteroWebProvider( HttpMessageInvoker transport, string apiKey, ZoteroWebBackoff? backoff = null, TimeProvider? clock = null )
    {
        ArgumentNullException.ThrowIfNull( transport );
        if ( !IsWellFormedKey( apiKey ) )
        {
            throw new ArgumentException( ZoteroErrors.ZoteroWebKeyMalformed, nameof( apiKey ) );
        }

        _transport = transport;
        _authorization = [ new( KeyHeader, apiKey ) ];
        _backoff = backoff ?? ZoteroWebBackoff.Default;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Whether <paramref name="apiKey"/> has the form of a Zotero API key: up to 64 ASCII letters and digits.</summary>
    public static bool IsWellFormedKey( string? apiKey ) => apiKey is { Length: > 0 and <= MaximumKeyLength } && KeyForm().IsMatch( apiKey );

    /// <summary>The user name of the key's owner once the API has described the key; it is not a secret.</summary>
    public string? AccountName => _account?.Username;

    /// <summary>
    /// Asks the API what the key may read. Connected means at least one library can be read; a key the API refuses or
    /// that may read no library is <see cref="ReferenceProviderStatus.Unauthorized"/> and is not sent again.
    /// </summary>
    public async Task<ReferenceProviderState> CheckAsync( CancellationToken ct = default )
    {
        try
        {
            var account = await DescribeKeyAsync( ct ).ConfigureAwait( false );
            return new( ReferenceProviderStatus.Connected, ZoteroItems.LibraryId( false, account.UserId ) );
        }
        catch ( ReferenceProviderException error )
        {
            return new( error.Status );
        }
    }

    /// <summary>The owner's library when the key may read it, then the group libraries it may read, at most <see cref="MaximumGroups"/>.</summary>
    public async Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct = default )
    {
        var account = _account ?? await DescribeKeyAsync( ct ).ConfigureAwait( false );
        var libraries = ImmutableArray.CreateBuilder<ReferenceLibraryInfo>();
        if ( account.Access?.User?.Library == true )
        {
            libraries.Add( new( ZoteroItems.LibraryId( false, account.UserId ), ZoteroErrors.ReferenceProviderOwnLibrary, false ) );
        }

        if ( account.Access?.Groups is not { Count: > 0 } granted )
            return libraries.ToImmutable();
        var all = granted.TryGetValue( AllGroups, out var every ) && every.Library;
        var groups = await ListAsync( "users/" + account.UserId.ToString( CultureInfo.InvariantCulture ) + "/groups?", MaximumGroups,
            ZoteroItems.ReadGroups, ct ).ConfigureAwait( false );
        libraries.AddRange( groups.Where( group => all || granted.TryGetValue( group.Id[ ( group.Id.IndexOf( ':' ) + 1 ) .. ], out var access ) && access.Library ) );
        return libraries.ToImmutable();
    }

    /// <summary>The collections of a library in title order, at most <see cref="MaximumCollections"/>.</summary>
    public Task<ImmutableArray<ReferenceCollection>> CollectionsAsync( string library, CancellationToken ct = default ) =>
        ListAsync( ZoteroItems.LibraryPath( library, false ) + "/collections?format=json&sort=title&", MaximumCollections,
            ( json, token ) => ZoteroItems.ReadCollections( json, library, token ), ct );

    public async Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default )
    {
        var path = ZoteroItems.ItemsPath( query, false );
        if ( query.Start >= MaximumRecords )
        {
            throw new ArgumentOutOfRangeException( nameof( query ) );
        }

        var answer = await ReadAsync( new Uri( Endpoint, path ), ct ).ConfigureAwait( false );
        var page = ZoteroItems.ReadItems( answer.Json, answer.Total, query.Start, ct );
        return page with
        {
            Total = Math.Min( page.Total, MaximumRecords )
        };
    }

    /// <summary>Reads what the key may read and remembers it; a key that may read no library is refused like a key the API refused.</summary>
    private async Task<ZoteroKeyAnswer> DescribeKeyAsync( CancellationToken ct )
    {
        var answer = await ReadAsync( new Uri( Endpoint, KeyPath ), ct ).ConfigureAwait( false );
        ZoteroKeyAnswer? account;
        try
        {
            account = JsonSerializer.Deserialize( answer.Json.Span, ZoteroWebJson.Default.ZoteroKeyAnswer );
        }
        catch ( JsonException error )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.InvalidResponse, ZoteroErrors.ReferenceProviderInvalidResponse, error );
        }

        if ( account is not { UserId: > 0 } )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.InvalidResponse, ZoteroErrors.ReferenceProviderInvalidResponse );
        }

        if ( account.Access?.User?.Library != true && account.Access?.Groups?.Values.Any( access => access.Library ) != true )
        {
            Refuse();
            throw new ReferenceProviderException( ReferenceProviderStatus.Unauthorized, ZoteroErrors.ZoteroWebKeyCannotRead );
        }

        _account = account;
        return account;
    }

    /// <summary>
    /// Every entry of a listing, page after page: the API's <c>Link: rel="next"</c> address is followed while it stays on
    /// <see cref="Endpoint"/>, the listing has not reached its <c>Total-Results</c> and fewer than <paramref name="maximum"/> were read.
    /// </summary>
    private async Task<ImmutableArray<T>> ListAsync<T>( string path, int maximum, Func<ReadOnlyMemory<byte>, CancellationToken, ImmutableArray<T>> read, CancellationToken ct )
    {
        var entries = ImmutableArray.CreateBuilder<T>();
        Uri? next = new( Endpoint, path + "limit=" + ReferenceQuery.MaximumPage.ToString( CultureInfo.InvariantCulture ) );
        while ( next is not null && entries.Count < maximum )
        {
            var answer = await ReadAsync( next, ct ).ConfigureAwait( false );
            var page = read( answer.Json, ct );
            entries.AddRange( page.Take( maximum - entries.Count ) );
            next = page.IsEmpty || answer.Total > 0 && entries.Count >= answer.Total ? null : answer.Next;
        }

        return entries.ToImmutable();
    }

    /// <summary>
    /// One successful answer from the API. A refused key is not sent again; an overloaded API is asked again after the
    /// wait it names, within <see cref="ZoteroWebBackoff"/>; any other answer is invalid.
    /// </summary>
    private async Task<ZoteroAnswer> ReadAsync( Uri address, CancellationToken ct )
    {
        for ( var attempt = 0; ; attempt ++ )
        {
            await WaitAsync( ct ).ConfigureAwait( false );
            using var response = await ZoteroHttp.SendAsync( _transport, address, _authorization, RequestTimeout, ZoteroErrors.ZoteroWebUnreachable, ct ).ConfigureAwait( false );
            if ( HeaderWait( response, BackoffHeader ) is { } backoff )
            {
                Postpone( backoff );
            }

            switch ( response.StatusCode )
            {
                case HttpStatusCode.OK when !ZoteroHttp.SpeaksApiVersion( response, false ):
                    throw new ReferenceProviderException( ReferenceProviderStatus.Unsupported, ZoteroErrors.ReferenceProviderInvalidResponse );
                case HttpStatusCode.OK:
                    var json = await ZoteroHttp.ReadBodyAsync( response, RequestTimeout, ZoteroErrors.ZoteroWebUnreachable, ct ).ConfigureAwait( false );
                    return new( json, ZoteroHttp.Total( response ), NextPage( response ) );
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    Refuse();
                    throw new ReferenceProviderException( ReferenceProviderStatus.Unauthorized, ZoteroErrors.ZoteroWebKeyRefused );
                case HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable:
                    var wait = RetryAfter( response ) ?? _backoff.FirstWait * Math.Pow( 2, attempt );
                    Postpone( wait );
                    if ( attempt >= _backoff.MaximumRetries || wait > _backoff.MaximumWait )
                    {
                        throw new ReferenceProviderException( ReferenceProviderStatus.Throttled, ZoteroErrors.ZoteroWebThrottled );
                    }

                    continue;
                default:
                    throw new ReferenceProviderException( ReferenceProviderStatus.InvalidResponse, ZoteroErrors.ReferenceProviderInvalidResponse );
            }
        }
    }

    /// <summary>Waits out a wait the API asked for, or refuses to send while it lasts longer than the policy waits; a refused key is never sent.</summary>
    private async Task WaitAsync( CancellationToken ct )
    {
        TimeSpan remaining;
        lock ( _gate )
        {
            if ( _refused )
            {
                throw new ReferenceProviderException( ReferenceProviderStatus.Unauthorized, ZoteroErrors.ZoteroWebKeyRefused );
            }

            remaining = _notBefore - _clock.GetUtcNow();
        }

        if ( remaining <= TimeSpan.Zero )
            return;
        if ( remaining > _backoff.MaximumWait )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.Throttled, ZoteroErrors.ZoteroWebThrottled );
        }

        await Task.Delay( remaining, _clock, ct ).ConfigureAwait( false );
    }

    private void Refuse()
    {
        lock ( _gate )
        {
            _refused = true;
        }
    }

    /// <summary>Sends nothing before <paramref name="wait"/> from now has passed, keeping a later time already asked for.</summary>
    private void Postpone( TimeSpan wait )
    {
        lock ( _gate )
        {
            var until = _clock.GetUtcNow() + wait;
            if ( until > _notBefore )
            {
                _notBefore = until;
            }
        }
    }

    /// <summary>The wait a <c>Retry-After</c> header names, as seconds or as a date.</summary>
    private TimeSpan? RetryAfter( HttpResponseMessage response ) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => Bounded( delta ),
        { Date: { } date } => Bounded( date - _clock.GetUtcNow() ),
        _ => null
    };

    /// <summary>A wait in whole seconds, as the <c>Backoff</c> header gives it.</summary>
    private static TimeSpan? HeaderWait( HttpResponseMessage response, string name ) =>
        int.TryParse( ZoteroHttp.Header( response, name ), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds ) ? Bounded( TimeSpan.FromSeconds( seconds ) ) : null;

    private static TimeSpan Bounded( TimeSpan wait ) => wait < TimeSpan.Zero ? TimeSpan.Zero : wait > LongestHeaderWait ? LongestHeaderWait : wait;

    /// <summary>The next page a <c>Link</c> header names, only when it is on <see cref="Endpoint"/>.</summary>
    private static Uri? NextPage( HttpResponseMessage response )
    {
        if ( !response.Headers.TryGetValues( "Link", out var links ) )
            return null;
        foreach ( var link in links )
        {
            foreach ( Match match in NextLink().Matches( link ) )
            {
                if ( Uri.TryCreate( match.Groups[ 1 ].Value, UriKind.Absolute, out var next ) && next.Scheme == Endpoint.Scheme && next.Authority == Endpoint.Authority )
                    return next;
            }
        }

        return null;
    }

    [ GeneratedRegex( "^[A-Za-z0-9]+$", RegexOptions.CultureInvariant, 100 ) ]
    private static partial Regex KeyForm();

    [ GeneratedRegex( """
        <([^<>\s]+)>\s*;\s*rel="next"
        """, RegexOptions.CultureInvariant, 100 ) ]
    private static partial Regex NextLink();

    private readonly record struct ZoteroAnswer( ReadOnlyMemory<byte> Json, int Total, Uri? Next );
}

/// <summary>What <c>keys/current</c> says about a key. The key itself, which the answer repeats, is deliberately not read.</summary>
internal sealed record ZoteroKeyAnswer( [ property: JsonPropertyName( "userID" ) ] long UserId, string? Username, ZoteroKeyAccess? Access );

/// <summary>The libraries a key may read: the owner's and groups by ID, or <c>all</c> groups.</summary>
internal sealed record ZoteroKeyAccess( ZoteroLibraryAccess? User, Dictionary<string, ZoteroLibraryAccess>? Groups );

internal sealed record ZoteroLibraryAccess( bool Library );

/// <summary>The key description's JSON, generated at build time, read with a bounded depth.</summary>
[ JsonSourceGenerationOptions( PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, MaxDepth = 8 ) ]
[ JsonSerializable( typeof( ZoteroKeyAnswer ) ) ]
internal sealed partial class ZoteroWebJson : JsonSerializerContext;
