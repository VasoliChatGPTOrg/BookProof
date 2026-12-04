namespace Vipl.BookProof.Core;

public enum CitationOwnership
{
    LinkedExisting = 1,

    /// <summary>
    /// Citation text written by a citation command. No command writes it yet, but the project format defines it
    /// (docs/design/citation-model.md) and <see cref="CitationLibrary"/> validation accepts it from saved projects.
    /// </summary>
    Generated = 2
}

/// <summary>Start counts UTF-16 units in the identified element's text. Text is the original cited range.</summary>
public sealed record CitationAnchor( string Path, string ElementId, string Text, int Start = 0 )
{
    internal bool IsValid => !string.IsNullOrWhiteSpace( Path ) && !Book.IsRemote( Path ) && Book.NormalizePath( Path ) == Path &&
        !string.IsNullOrWhiteSpace( ElementId ) && !string.IsNullOrWhiteSpace( Text ) &&
        Start >= 0 && Start <= int.MaxValue - Text.Length;
}

public sealed record CitationItem( BibliographicKey Key, string? LocatorType = null, string? LocatorValue = null,
    string? Prefix = null, string? Suffix = null, bool SuppressAuthor = false )
{
    internal bool HasValidLocator => LocatorType is null && LocatorValue is null ||
        !string.IsNullOrWhiteSpace( LocatorType ) && !string.IsNullOrWhiteSpace( LocatorValue );

    internal long HistoryBytes => Key.HistoryBytes + CitationLibrary.TextBytes( LocatorType, LocatorValue, Prefix, Suffix ) + sizeof( bool );
}

/// <summary>
/// One citation cluster can cite several items in order and keeps its identity across source edits. Two clusters are equal
/// when their identity, ownership, anchor and items, in order, are equal.
/// </summary>
public sealed record CitationOccurrence( Guid Id, CitationOwnership Ownership, CitationAnchor Anchor, ImmutableArray<CitationItem> Items )
{
    public bool Equals( CitationOccurrence? other ) => other is not null && Id == other.Id && Ownership == other.Ownership &&
        Anchor == other.Anchor && ContentEquality.Same( Items, other.Items );

    public override int GetHashCode() => HashCode.Combine( Id, Ownership, Anchor, ContentEquality.Hash( Items ) );
}
