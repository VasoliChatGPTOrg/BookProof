using ImageEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

/// <summary>The commands of the images in the content.</summary>
public static class ImageCommands
{
    public const string Edit = "insert-image";
    public const string Align = "image-align";
    public const string Remove = "image-remove";

    public static ImmutableArray<ImageEntry> Editing { get; } = [
        ( Edit, "InsertOrEditImage", "image" )
    ];

    public static ImmutableArray<ImageEntry> Layout { get; } = [
        ( Align, "RibbonImageAlignment", "align-center" )
    ];
}
