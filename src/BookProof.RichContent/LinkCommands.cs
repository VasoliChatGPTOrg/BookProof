using LinkEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

/// <summary>The commands that link the content to a place in the book or outside it.</summary>
public static class LinkCommands
{
    public const string Link = "insert-link";
    public const string Edit = "edit-link";
    public const string Remove = "remove-link";
    public const string CrossReference = "insert-cross-reference";

    public static ImmutableArray<LinkEntry> Editing { get; } = [
        ( Link, "InsertOrEditLink", "link" )
    ];

    /// <summary>The edit of a link that the selection is in.</summary>
    public static ImmutableArray<LinkEntry> Selected { get; } = [
        ( Edit, "RibbonEditLink", "link" )
    ];

    public static ImmutableArray<LinkEntry> References { get; } = [
        ( CrossReference, "RibbonCrossReference", "link" )
    ];
}
