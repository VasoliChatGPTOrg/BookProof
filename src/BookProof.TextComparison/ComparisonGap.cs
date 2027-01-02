namespace Vipl.BookProof.TextComparison;

/// <summary>A place where one text lacks what the other one has.</summary>
/// <param name="Change">The difference; its text stands on the other side.</param>
/// <param name="Side">The text with the gap.</param>
/// <param name="Position">Where the missing text would stand.</param>
/// <param name="Follows">Whether the missing text belongs after the word that ends at the position, not before the one that begins there.</param>
/// <param name="Space">The length of the white space between the two words around the gap.</param>
/// <param name="Passages">How many whole passages are missing, or 0 when words are missing inside one.</param>
public sealed record ComparisonGap( TextChange Change, BookSide Side, int Position, bool Follows, int Space, int Passages );

public sealed partial record Comparison
{
    /// <summary>The gaps of one text, in order.</summary>
    public IEnumerable<ComparisonGap> Gaps( BookSide side ) => Changes.Select( GapOf ).OfType<ComparisonGap>().Where( gap => gap.Side == side );

    /// <summary>The gap that a difference leaves, or null when both texts have words there.</summary>
    public ComparisonGap? GapOf( TextChange change )
    {
        if ( change.Category == ChangeKind.Changed )
            return null;
        var added = change.Category == ChangeKind.Added;
        var ( holder, start, length ) = added ? ( After, change.AfterStart, change.AfterLength ) : ( Before, change.BeforeStart, change.BeforeLength );
        TextGap before = TextGap.At( holder, start ), after = TextGap.At( holder, start + length );
        var place = TextGap.At( added ? Before : After, added ? change.BeforeStart : change.AfterStart );
        var passages = before.Break == GapBreak.Block && after.Break == GapBreak.Block
            ? holder.Blocks.Count( block => block.Start < start + length && block.Start + block.Length > start )
            : 0;
        var follows = place.Left is not null && ( place.Right is null || ( passages > 0 ? EndsChapter() : before.Break != GapBreak.Block ) );
        return new( change,
            added ? BookSide.Original : BookSide.Revision,
            follows ? place.Start : place.End,
            follows,
            place.Break == GapBreak.None ? place.End - place.Start : 0,
            passages );

        // Passages missing between two chapters belong to the chapter that has them in the other text.
        bool EndsChapter() => place.Left.Document.Path != place.Right.Document.Path && before.Left is { } previous && previous.Document.Path == before.Right?.Document.Path;
    }
}
