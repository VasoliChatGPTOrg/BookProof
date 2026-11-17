using BookProof.Core;

namespace BookProof.App;

internal sealed record SearchRequest( BookSide Side, string? Path, bool Pdf, int Scope, bool Rendered, SourceSearchOptions Settings, string Query );
internal sealed record SearchSnapshot( EditingSession Session, IReadOnlyDictionary<BookSide, Book> Books,
    SourceSearchResult Result, string Target, IReadOnlyList<string> Skipped )
{
    internal bool Complete=>! Result.Truncated && Result.Unmapped == 0 && Skipped.Count == 0;
}

internal sealed class DocumentSearch
{
    private readonly SemaphoreSlim _rendered = new( 1, 1 );
    internal SearchSnapshot? Current
    {
        get; set;
    }
    internal async Task<SearchSnapshot> FindAsync( EditingSession session, SearchRequest request, CancellationToken ct )
    {
        var inputs = new List<SourceSearchInput>( );
        var skipped = new List<string>( );
        var books = new Dictionary<BookSide, Book>( );
        var resources = new Dictionary<BookSide, IReadOnlyDictionary<string, byte[ ]>>( );
        void Add( BookSide side, Book book, string path )
        {
            try
            {
                books[ side ] = book;
                var buffer = session.Buffers.FirstOrDefault( buffer=>buffer.Side == side && buffer.Path == path );
                var document = book.AllDocuments.FirstOrDefault( document=>document.Path == path );
                if ( request.Rendered && ( document == null || buffer?.Error != null ) )
                {
                    skipped.Add( path + ": " + ( document == null ? "Rendered search requires HTML/XHTML content.":"Invalid source draft; rendered search is unavailable." ) );
                    return;
                }
                if ( request.Rendered && ! resources.ContainsKey( side ) )
                {
                    resources[ side ] = new Dictionary<string, byte[ ]>( book.Resources, StringComparer.Ordinal );
                }

                inputs.Add( new( side, path, buffer?.Draft ?? document?.Serialize( ) ?? Book.Decode( book.Resources[ path ] ), side == BookSide.Original || document == null )
                {
                    RequireXhtml = book.IsEpub && document != null
                } );
            }
            catch ( Exception error ) when ( error is ArgumentException or System.Text.DecoderFallbackException or InvalidDataException )
            {
                skipped.Add( path + ": " + error.Message );
            }
        }
        string target;
        if ( request.Scope == 0 )
        {
            var book = session.BookFor( request.Side );
            if ( request.Pdf || book == null || request.Path == null )
            {
                throw new InvalidOperationException( "Current document · select an original/revision book source first. PDF is not a text search target." );
            }

            target = $"Current document · {request.Side} · {request.Path}";
            Add( request.Side, book, request.Path );
        }
        else
        {
            var book = session.Project.After ?? throw new InvalidOperationException( "Revision EPUB · open a revision first." );
            target = "Revision EPUB · " + book.Name;
            foreach ( var resource in book.GetResourceCatalog( ).Where( resource=>request.Rendered ? resource.IsContent:resource.IsText ) )
            {
                Add( BookSide.Revision, book, resource.Path );
            }
        }
        SourceSearchResult result;
        if ( request.Rendered )
        {
            await _rendered.WaitAsync( ct );
            try
            {
                result = await Task.Run( ( )=>SourceSearch.FindRendered( inputs, request.Query, resources, ct:ct, options:request.Settings ), ct );
            }
            finally
            {
                _rendered.Release( );
            }
        }
        else
        {
            result = await Task.Run( ( )=>SourceSearch.Find( inputs, request.Query, ct:ct, options:request.Settings ), ct );
        }

        skipped.AddRange( result.SkippedResources );
        return new( session, books, result, target, skipped );
    }
}
