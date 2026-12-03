namespace Vipl.BookProof.Core.Markup;

/// <summary>EPUB and accessibility vocabulary shared by inspection and source note editing.</summary>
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

    public static bool HasType( string? types, string type ) => ( types ?? "" ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Contains( type, StringComparer.Ordinal );

    public static bool IsNote( string? types, string? role ) => HasType( types, Footnote ) || HasType( types, Endnote ) || role is FootnoteRole or EndnoteRole;

    public static bool IsReference( string? types, string? role ) => HasType( types, Reference ) || role == ReferenceRole;

    public static bool IsBacklink( string? types, string? role ) => HasType( types, Backlink ) || role == BacklinkRole;
}
