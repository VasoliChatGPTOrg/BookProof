using AngleSharp.Dom;

namespace Vipl.BookProof.BookModel;

public interface INavigationSource
{
    string Path { get; }
    string ValidPreview { get; }
}

public sealed record NavigationDocument( string Path, string Source, bool InSpine );

public sealed record NavigationInput( string Name, ImmutableArray<NavigationDocument> Documents, ImmutableDictionary<string, ImmutableArray<byte>> Resources )
{
    public NavigationInput( string name, IReadOnlyList<NavigationDocument> documents, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
        : this( name, [ .. documents ], resources.ToImmutableDictionary( StringComparer.Ordinal ) )
    {
    }

    public static NavigationInput Capture( Book book, IEnumerable<INavigationSource> buffers )
    {
        var drafts = buffers.ToDictionary( b => b.Path, b => b.ValidPreview, StringComparer.Ordinal );
        return new( book.Name,
            [ .. book.AllDocuments.Select( document => new NavigationDocument( document.Path, drafts.GetValueOrDefault( document.Path ) ?? document.Serialize(), book.Documents.Contains( document ) ) ) ],
            book.Resources.Snapshot() );
    }

    /// <summary>Creates an isolated projection book. The caller owns the rendered documents and their lifetime.</summary>
    public Book Render( Func<Book, NavigationDocument, IDocument> render, CancellationToken ct )
    {
        var book = new Book
        {
            Name = Name
        };
        foreach ( var pair in Resources )
        {
            book.Resources[ pair.Key ] = pair.Value;
        }

        foreach ( var document in Documents )
        {
            ct.ThrowIfCancellationRequested();
            var content = new ContentDocument
            {
                Path = document.Path,
                OriginalHtml = document.Source,
                Dom = render( book, document )
            };
            book.AddParsedDocument( content, document.InSpine );
        }

        return book;
    }
}
