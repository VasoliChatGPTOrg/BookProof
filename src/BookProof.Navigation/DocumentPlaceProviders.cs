using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Opt-in providers for hosts with document search or a committed comparison.</summary>
public static class DocumentPlaceProviders
{
    public static PlaceSearchProvider Text( Func<EditingSession, SearchRequest, CancellationToken, Task<SearchSnapshot>> search, Func<SourceSearchMatch, string> location ) =>
        new( SearchCategory.Text,
            async ( session, request, limit, ct ) =>
        {
            ct.ThrowIfCancellationRequested();
            if ( limit <= 0 )
                return [];

            var snapshot = await search( session, request, ct );
            ct.ThrowIfCancellationRequested();
            if ( !snapshot.BelongsTo( session ) )
                return [];

            var matches = new List<PlaceMatch>();
            foreach ( var match in snapshot.Result.Matches.Take( limit ) )
            {
                ct.ThrowIfCancellationRequested();
                var document = match.Document;
                var book = snapshot.Books[ document.Side ];
                matches.Add( new( SearchCategory.Text, match.Excerpt, location( match ), match )
                {
                    SearchedBooks = snapshot.Books,
                    CanOpen = current => ReferenceEquals( current, session ) && BookPlaces.HasResource( current, book, document.Side, document.Path )
                } );
            }
            return matches;
        } );

    public static PlaceSearchProvider Changes( ReviewAnalysis review, Func<TextChange, TextScope, ( string Title, string Detail )> label ) =>
        new( SearchCategory.Changes, ( session, request, limit, ct ) => Task.FromResult( ChangesIn( session, review, label, request.Query, limit, ct ) ) );

    private static IReadOnlyList<PlaceMatch> ChangesIn( EditingSession session, ReviewAnalysis review,
        Func<TextChange, TextScope, ( string Title, string Detail )> label, string query, int limit, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( limit <= 0 || review.Comparison is not { } comparison || !review.IsComparisonCurrent( session.Project ) )
            return [];

        var matches = new List<PlaceMatch>();
        foreach ( var change in comparison.Changes )
        {
            ct.ThrowIfCancellationRequested();
            if ( !BookPlaces.Matches( change.BeforeText, query ) && !BookPlaces.Matches( change.AfterText, query ) )
                continue;
            var ( title, detail ) = label( change, comparison.Options.Scope );
            matches.Add( new( SearchCategory.Changes, title, detail, change )
            {
                CanOpen = CanOpen
            } );
            if ( matches.Count >= limit )
                break;
        }
        return matches;

        // A replacement comparison can contain the same fingerprint, even after its options changed.
        bool CanOpen( EditingSession current ) => ReferenceEquals( current, session ) &&
            ReferenceEquals( review.Comparison, comparison ) && review.IsComparisonCurrent( current.Project );
    }
}
