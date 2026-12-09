namespace Vipl.BookProof.Core.Markup;

/// <summary>EPUB and accessibility vocabulary of notes and of the index, shared by inspection, source note and index editing and print (#595).</summary>
public static class NoteSemantics
{
    public const string Footnote = "footnote";
    public const string Endnote = "endnote";
    public const string Reference = "noteref";
    public const string Backlink = "backlink";
    public const string FootnoteRole = "doc-footnote";
    public const string EndnoteRole = "doc-endnote";
    public const string ReferenceRole = "doc-noteref";
    public const string BacklinkRole = "doc-backlink";
    public const string BacklinkLabel = "↩";
    public const string Index = "index";
    public const string IndexTerm = "index-term";
    public const string IndexEntry = "index-entry";
    public const string IndexEntryList = "index-entry-list";
    public const string IndexLocator = "index-locator";
    public const string IndexGroup = "index-group";
    public const string IndexRole = "doc-index";
    private const string FootnoteCollection = "footnotes";
    public const string EndnoteCollection = "endnotes";
    private const string RearnoteCollection = "rearnotes";
    public const string EndnoteCollectionRole = "doc-endnotes";

    public static bool HasType( string? types, string type ) => ( types ?? "" ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Contains( type, StringComparer.Ordinal );

    public static bool IsNote( string? types, string? role ) => HasType( types, Footnote ) || HasType( types, Endnote ) || role is FootnoteRole or EndnoteRole;

    public static bool IsReference( string? types, string? role ) => HasType( types, Reference ) || role == ReferenceRole;

    public static bool IsBacklink( string? types, string? role ) => HasType( types, Backlink ) || role == BacklinkRole;

    /// <summary>Whether a section collects notes, such as the endnotes at the end of a chapter or book.</summary>
    public static bool IsCollection( string? types, string? role ) => HasType( types, FootnoteCollection ) || HasType( types, EndnoteCollection ) ||
        HasType( types, RearnoteCollection ) || role == EndnoteCollectionRole;
}
