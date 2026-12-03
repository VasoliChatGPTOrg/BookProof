namespace Vipl.BookProof.Core;

internal sealed record BookRevision( Book? Book, long Resources, ImmutableArray<( ContentDocument Document, long Revision )> Documents, ImmutableArray<MetadataItem> Metadata )
{
    internal static BookRevision Capture( Book? book ) => new( book,
        book?.Resources.Revision ?? 0,
        book?.AllDocuments.Select( document => ( document, document.Revision ) ).ToImmutableArray() ?? [],
        book?.Metadata ?? [] );

    internal bool Matches( BookRevision? other ) => other is not null && ReferenceEquals( Book, other.Book ) && Resources == other.Resources && Documents.SequenceEqual( other.Documents ) && Metadata.SequenceEqual( other.Metadata );

    internal bool MatchesCurrent( Book? book )
    {
        if ( !ReferenceEquals( Book, book ) )
            return false;
        if ( book is null )
            return true;
        return Resources == book.Resources.Revision && Documents.SequenceEqual( book.AllDocuments.Select( document => ( document, document.Revision ) ) ) && Metadata.SequenceEqual( book.Metadata );
    }
}
