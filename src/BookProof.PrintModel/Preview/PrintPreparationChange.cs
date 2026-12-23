namespace Vipl.BookProof.PrintModel;

/// <summary>What preparing a print did to a block of the book (#427).</summary>
public enum PrintPreparationChangeKind
{
    /// <summary>The wording of the block changed.</summary>
    Text,

    /// <summary>The block became another element, was joined, split, added or left out, or lost or gained an image.</summary>
    Structure,

    /// <summary>The block keeps its element and wording; its attributes or the markup inside it changed.</summary>
    Style
}

/// <summary>
/// A block of a content document as one side of a change has it (#427): the start tags the other side does not have, and the
/// block's own wording with its white space collapsed, without that of the blocks inside it.
/// </summary>
/// <param name="Position">The document and the block's ID or structural path in it, as the layout of the pages names it.</param>
/// <param name="SourceOffset">The offset of the block's start tag in the text of that document.</param>
/// <param name="Markup">The start tags that differ from the other side, or empty.</param>
/// <param name="Text">The block's own wording, or empty.</param>
public sealed record PrintPreparedBlock( PrintPosition Position, int SourceOffset, string Markup, string Text );

/// <summary>
/// One difference between the book and the copy of it that was printed (#427): the blocks of the book and the blocks they became in
/// the copy, in reading order. A side is empty where preparing the copy added a block or left one out.
/// </summary>
public sealed record PrintPreparationChange( PrintPreparationChangeKind Kind, ImmutableArray<PrintPreparedBlock> Before, ImmutableArray<PrintPreparedBlock> After )
{
    /// <summary>
    /// The block of the copy whose laid-out text shows the place of the change in the print: the changed block, or the nearest one
    /// with text where the change left none. Null in a document without text.
    /// </summary>
    public PrintPosition? Place { get; init; }
}
