using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Read-only targets in the current pair of books. Only the host dispatcher reads live drafts.</summary>
internal sealed class BookPlaces( SearchText text )
{
    internal static bool Matches( string? value, string query ) => value?.Contains( query, StringComparison.CurrentCultureIgnoreCase ) == true;

    internal Task<IReadOnlyList<PlaceMatch>> StructureAsync( EditingSession session, SearchRequest request, int limit, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( limit <= 0 )
            return Task.FromResult<IReadOnlyList<PlaceMatch>>( [] );

        // Parsing the outline only needs the source, even when the palette requested rendered text.
        var captured = new SearchInputCapture( session, request, text, ct, includeResources: false ).Capture();
        return Task.Run( () => Structure( captured, request.Query, limit, ct ), ct );
    }

    private IReadOnlyList<PlaceMatch> Structure( CapturedSearch captured, string query, int limit, CancellationToken ct )
    {
        var matches = new List<PlaceMatch>();
        foreach ( var document in captured.Inputs )
        {
            ct.ThrowIfCancellationRequested();
            var book = captured.Books[ document.Side ];
            foreach ( var landmark in SourceOutline.Read( document.Source ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( !Matches( landmark.Label, query ) )
                    continue;
                DocumentLocation location = new( document.Side, document.Path, landmark.Id )
                {
                    SourceOffset = landmark.Offset
                };
                var detail = text( "SearchStructureDetail", document.Side, document.Path, landmark.Line );
                matches.Add( new( SearchCategory.Structure, landmark.Label, detail, location )
                {
                    CanOpen = session => HasSource( session, book, document )
                } );
                if ( matches.Count >= limit )
                    return matches;
            }
        }

        return matches;
    }

    private static bool HasSource( EditingSession session, Book book, SourceSearchInput document )
    {
        if ( !HasResource( session, book, document.Side, document.Path ) )
            return false;
        var buffer = session.FindBuffer( document.Side, document.Path );
        return ( buffer?.Draft ?? book.GetResourceSource( document.Path ) ) == document.Source;
    }

    internal Task<IReadOnlyList<PlaceMatch>> FilesAsync( EditingSession session, SearchRequest request, int limit, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<PlaceMatch>>( [ .. Files( session, request.Query, ct ).Take( limit ) ] );
    }

    private IEnumerable<PlaceMatch> Files( EditingSession session, string query, CancellationToken ct )
    {
        foreach ( var side in new[] { BookSide.Revision, BookSide.Original } )
        {
            if ( session.BookFor( side ) is not { } book )
                continue;
            foreach ( var resource in book.GetResourceCatalog() )
            {
                ct.ThrowIfCancellationRequested();
                var path = resource.Path;
                if ( !resource.IsText || !Matches( path, query ) )
                    continue;
                yield return new( SearchCategory.Files, path, text( "TwoPartDetail", side, path ), new DocumentLocation( side, path ) )
                {
                    CanOpen = current => HasResource( current, book, side, path )
                };
            }
        }
    }

    internal static bool HasResource( EditingSession session, Book book, BookSide side, string path ) =>
        ReferenceEquals( session.BookFor( side ), book ) && book.Resources.ContainsKey( path );
}
