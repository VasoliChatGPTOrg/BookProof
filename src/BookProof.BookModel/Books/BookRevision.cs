namespace Vipl.BookProof.BookModel;

/// <summary>Tests a committed book against the exact resources, document revisions and metadata a reader saw.</summary>
public sealed record BookRevision
{
    private BookRevision( Book? book )
    {
        Book = book;
        Resources = book?.Resources.Revision ?? 0;
        Documents = book?.AllDocuments.Select( document => ( document, document.Revision ) ).ToImmutableArray() ?? [];
        Metadata = book?.Metadata ?? [];
    }

    public Book? Book { get; }

    private long Resources { get; }

    private ImmutableArray<( ContentDocument Document, long Revision )> Documents { get; }

    private ImmutableArray<MetadataItem> Metadata { get; }

    public static BookRevision Capture( Book? book ) => new( book );

    public bool Matches( BookRevision? other ) => other is not null && ReferenceEquals( Book, other.Book ) && Resources == other.Resources && Documents.SequenceEqual( other.Documents ) && Metadata.SequenceEqual( other.Metadata );

    public bool MatchesCurrent( Book? book )
    {
        if ( !ReferenceEquals( Book, book ) )
            return false;
        if ( book is null )
            return true;
        return Resources == book.Resources.Revision && Documents.SequenceEqual( book.AllDocuments.Select( document => ( document, document.Revision ) ) ) && Metadata.SequenceEqual( book.Metadata );
    }
}
