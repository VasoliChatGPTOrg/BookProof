using System.Text.RegularExpressions;

namespace Vipl.BookProof.DocumentNavigation;

public static partial class SourceSearch
{
    public static TimeSpan RegexTimeout { get; } = TimeSpan.FromMilliseconds( 250 );

    /// <summary>The match limit both searches accept: one match or more.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The limit is below one.</exception>
    private static void RequireMatchLimit( int limit ) => ArgumentOutOfRangeException.ThrowIfLessThan( limit, 1 );

    /// <summary>
    /// Resolves the options and pattern of the query and runs the search with them; an empty query matches nothing, so the
    /// search does not run. Each entry point rejects a limit below one with <see cref="RequireMatchLimit"/> first.
    /// </summary>
    private static SourceSearchResult Search( string query, SourceSearchOptions? options, Func<SourceSearchOptions, Regex?, SourceSearchResult> search )
    {
        if ( query.Length == 0 )
            return new( [], false );
        var settings = options ?? new();
        return search( settings, SearchPattern( query, settings ) );
    }

    private static Regex? SearchPattern( string query, SourceSearchOptions options ) => !options.UseRegex ? null :
        new Regex( query, RegexOptions.CultureInvariant | RegexOptions.Multiline | ( options.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase ), RegexTimeout );

    private static IEnumerable<( int Offset, int Length )> SearchMatches( string source, string query, SourceSearchOptions options, Regex? regex, CancellationToken ct )
    {
        if ( regex is not null )
        {
            for ( var match = regex.Match( source ); match.Success; match = match.NextMatch() )
            {
                ct.ThrowIfCancellationRequested();
                if ( !options.WholeWord || SourceText.WholeWord( source, match.Index, match.Length ) )
                {
                    yield return ( match.Index, match.Length );
                }
            }
            yield break;
        }
        var position = 0;
        while ( position <= source.Length - query.Length )
        {
            ct.ThrowIfCancellationRequested();
            var offset = source.IndexOf( query, position, options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase );
            if ( offset < 0 )
            {
                yield break;
            }

            if ( !options.WholeWord || SourceText.WholeWord( source, offset, query.Length ) )
            {
                yield return ( offset, query.Length );
            }

            position = offset + query.Length;
        }
    }
}
