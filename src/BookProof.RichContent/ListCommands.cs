namespace Vipl.BookProof.RichContent;

/// <summary>The commands of the lists in the content.</summary>
public static class ListCommands
{
    public const string Bulleted = "list";
    public const string Numbered = "ordered-list";
    public const string Indent = "indent-list";
    public const string Outdent = "outdent-list";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Bulleted, "BulletedList", "list" ),
        ( Numbered, "NumberedList", "ordered-list" ),
        ( Indent, "IndentListItems", "indent" ),
        ( Outdent, "OutdentListItems", "outdent" )
    ];
}
