using System.Text;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Search;

internal sealed record CapturedSearch( ImmutableArray<SourceSearchInput> Inputs, ImmutableDictionary<BookSide, Book> Books,
    ImmutableDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>> Resources, string Target, ImmutableArray<string> Skipped );

/// <summary>Captures live books and drafts on their owner thread; matching receives only immutable source and resource inputs.</summary>
internal sealed class SearchInputCapture( EditingSession session, SearchRequest request )
{
    private readonly List<SourceSearchInput> _inputs = [];
    private readonly List<string> _skipped = [];
    private readonly Dictionary<BookSide, Book> _books = [];
    private readonly Dictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>> _resources = [];

    internal CapturedSearch Capture()
    {
        var target = request.Scope switch
        {
            FindScope.CurrentDocument => CaptureCurrentDocument(),
            FindScope.LoadedBooks => CaptureLoadedBooks(),
            _ => CaptureRevision()
        };
        return new( [ .. _inputs ], _books.ToImmutableDictionary(), _resources.ToImmutableDictionary(), target, [ .. _skipped ] );
    }

    private string CaptureCurrentDocument()
    {
        var book = session.BookFor( request.Side );
        if ( request.Pdf || book is null || request.Path is null )
        {
            throw new BookOperationRefusedException( UiText.CurrentDocumentSelectAnOriginalRevisionBookSourceFirst );
        }

        Add( request.Side, book, request.Path );
        return UiText.Format( UiText.FindCurrentDocumentTarget, request.Side, request.Path );
    }

    private string CaptureLoadedBooks()
    {
        foreach ( var side in new[] { BookSide.Revision, BookSide.Original } )
        {
            if ( session.BookFor( side ) is { } book )
            {
                AddResources( side, book );
            }
        }

        return UiText.SearchLoadedBooks;
    }

    private string CaptureRevision()
    {
        var book = session.Project.After ?? throw new BookOperationRefusedException( UiText.RevisionEPUBOpenARevisionFirst );
        AddResources( BookSide.Revision, book );
        return UiText.Format( UiText.FindRevisionTarget, book.Name );
    }

    private void AddResources( BookSide side, Book book )
    {
        foreach ( var resource in book.GetResourceCatalog().Where( resource => request.Rendered ? resource.IsContent : resource.IsText ) )
        {
            Add( side, book, resource.Path );
        }
    }

    private void Add( BookSide side, Book book, string path )
    {
        try
        {
            _books[ side ] = book;
            var buffer = session.FindBuffer( side, path );
            var document = book.FindDocument( path );
            switch ( request.Rendered )
            {
                case true when document is null || buffer?.Error is not null:
                    _skipped.Add( UiText.Format( UiText.FindSkippedResource, path, document is null ? UiText.RenderedSearchRequiresContent : UiText.RenderedSearchInvalidDraft ) );
                    return;
                case true when !_resources.ContainsKey( side ):
                    _resources[ side ] = book.Resources.Snapshot();
                    break;
            }

            _inputs.Add( new( side, path, buffer?.Draft ?? book.GetResourceSource( path ), !session.CanEditSource( side, path ) )
            {
                RequireXhtml = book.IsEpub && document is not null
            } );
        }
        catch ( Exception error ) when ( error is ArgumentException or DecoderFallbackException or InvalidDataException )
        {
            _skipped.Add( UiText.Format( UiText.FindSkippedResource, path, error.Message ) );
        }
    }
}
