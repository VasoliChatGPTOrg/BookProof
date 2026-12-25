using System.Collections.Concurrent;

namespace Vipl.BookProof.References;

/// <summary>
/// A page of a library and whether it came from what was read earlier because the provider could not be read;
/// <paramref name="Status"/> says why: not answering, refusing the credential or asking to wait.
/// </summary>
public sealed record ReferenceReading( ReferencePage Page, bool Offline, ReferenceProviderStatus Status = ReferenceProviderStatus.Connected );

/// <summary>
/// Reads pages of a provider's library and remembers them, so a search still shows real records when the provider
/// stops answering. Nothing is invented: offline results are only records this reader received earlier.
/// </summary>
public sealed class ReferenceLibraryReader( IReferenceProvider provider )
{
    /// <summary>How many pages are remembered before the oldest are dropped.</summary>
    private const int RememberedPages = 64;

    private readonly ConcurrentDictionary<ReferenceQuery, ( ReferencePage Page, long Order )> _pages = new();
    private long _order;

    public IReferenceProvider Provider => provider;

    /// <summary>
    /// The page <paramref name="query"/> asks for. When the provider cannot be read, the same page as read earlier, or
    /// else the remembered records of that library matching the search, marked offline.
    /// </summary>
    public async Task<ReferenceReading> ReadAsync( ReferenceQuery query, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( query );
        ct.ThrowIfCancellationRequested();
        query = query with
        {
            Search = string.IsNullOrWhiteSpace( query.Search ) ? null : query.Search.Trim()
        };
        try
        {
            var page = await provider.ItemsAsync( query, ct ).ConfigureAwait( false );
            // A provider can complete after the workspace has already replaced this search.
            ct.ThrowIfCancellationRequested();
            Remember( query, page );
            return new( page, false );
        }
        catch ( ReferenceProviderException error )
        {
            ct.ThrowIfCancellationRequested();
            return new( _pages.TryGetValue( query, out var remembered ) ? remembered.Page : Remembered( query ), true, error.Status );
        }
    }

    private void Remember( ReferenceQuery query, ReferencePage page )
    {
        _pages[ query ] = ( page, Interlocked.Increment( ref _order ) );
        foreach ( var stale in _pages.OrderByDescending( entry => entry.Value.Order ).Skip( RememberedPages ) )
        {
            _pages.TryRemove( stale.Key, out _ );
        }
    }

    /// <summary>The remembered records of the query's library that match its search, in the order they were first read.</summary>
    private ReferencePage Remembered( ReferenceQuery query )
    {
        var matching = _pages
            .Where( entry => entry.Key.Library == query.Library && ( query.Collection is null || entry.Key.Collection == query.Collection ) )
            .OrderBy( entry => entry.Value.Order )
            .SelectMany( entry => entry.Value.Page.Items )
            .DistinctBy( item => item.Key )
            .Where( item => Matches( item.Metadata, query.Search ) )
            .ToArray();
        return new( [ .. matching.Skip( query.Start ).Take( query.Limit ) ], matching.Length, query.Start, 0 );
    }

    /// <summary>Whether every word of <paramref name="search"/> is in the title, a creator, the date or an identifier.</summary>
    private static bool Matches( BibliographicMetadata metadata, string? search )
    {
        if ( string.IsNullOrWhiteSpace( search ) )
            return true;
        string?[] fields = [ metadata.Title,
            metadata.Date,
            metadata.Doi,
            metadata.Isbn,
            metadata.Issn,
            metadata.Container,
            metadata.Publisher,
            metadata.Series,
            .. metadata.Creators.SelectMany( creator => new[] { creator.Family, creator.Given, creator.Literal } ) ];
        return search
            .Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries )
            .All( word => fields.Any( field => field?.Contains( word, StringComparison.CurrentCultureIgnoreCase ) == true ) );
    }
}
