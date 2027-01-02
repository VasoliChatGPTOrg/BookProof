using ImageEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

/// <summary>A part of an image that the image dialog edits; the dialog opens with this field ready for the keyboard.</summary>
public enum ImageField
{
    File, AlternativeText, Size
}

/// <summary>The commands of the images in the content.</summary>
public static class ImageCommands
{
    public const string Edit = "insert-image";
    public const string Replace = "image-replace";
    public const string AlternativeText = "image-alt";
    public const string Size = "image-size";
    public const string Align = "image-align";
    public const string Remove = "image-remove";

    public static ImmutableArray<ImageEntry> Editing { get; } = [
        ( Edit, "InsertOrEditImage", "image" )
    ];

    /// <summary>The edits of an image that the selection is at. Each one names the field of the image dialog where it starts.</summary>
    public static ImmutableArray<( string Id, string TitleKey, string Icon, ImageField Field )> Selected { get; } = [
        ( Replace, "RibbonReplaceImage", "image", ImageField.File ),
        ( AlternativeText, "RibbonAltText", "edit", ImageField.AlternativeText ),
        ( Size, "Size", "settings", ImageField.Size )
    ];

    public static ImmutableArray<ImageEntry> Layout { get; } = [
        ( Align, "RibbonImageAlignment", "align-center" )
    ];
}
