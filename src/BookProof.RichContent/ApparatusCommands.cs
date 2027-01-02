using ApparatusEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

/// <summary>The commands of the notes and the index of the book.</summary>
public static class ApparatusCommands
{
    public const string Footnote = "insert-footnote";
    public const string EditReference = "footnote-edit";
    public const string Endnote = "insert-endnote";
    public const string Remove = "footnote-remove";
    public const string Renumber = "footnote-renumber";
    public const string IndexEntry = "insert-index-entry";
    public const string Index = "insert-index";

    public static ImmutableArray<ApparatusEntry> Indexes { get; } = [
        ( Index, "RibbonInsertIndex", "book" )
    ];

    public static ImmutableArray<ApparatusEntry> Footnotes { get; } = [
        ( Footnote, "InsertOrEditFootnote", "footnote" )
    ];

    /// <summary>The edit of a note that the selection is at.</summary>
    public static ImmutableArray<ApparatusEntry> Selected { get; } = [
        ( EditReference, "RibbonEditReference", "edit" )
    ];

    public static ImmutableArray<ApparatusEntry> Removal { get; } = [
        ( Remove, "RibbonRemoveFootnote", "trash" )
    ];

    public static ImmutableArray<ApparatusEntry> Numbering { get; } = [
        ( Renumber, "RibbonRenumberFootnotes", "ordered-list" )
    ];

    public static ImmutableArray<ApparatusEntry> Endnotes { get; } = [
        ( Endnote, "RibbonEndnote", "footnote" )
    ];

    public static ImmutableArray<ApparatusEntry> Entries { get; } = [
        ( IndexEntry, "RibbonIndexEntry", "bookmark" )
    ];
}
