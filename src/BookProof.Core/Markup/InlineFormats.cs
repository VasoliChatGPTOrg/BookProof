namespace Vipl.BookProof.Core.Markup;

[ Flags ]
public enum InlineFormat
{
    None = 0, Bold = 1, Italic = 2, Underline = 4, Strikethrough = 8, Superscript = 16, Subscript = 32
}

/// <summary>Inline appearance shared by source commands and rendering, with visual tags separate from author semantics.</summary>
public static class InlineFormats
{
    public const InlineFormat All = InlineFormat.Bold | InlineFormat.Italic | InlineFormat.Underline | InlineFormat.Strikethrough | InlineFormat.Superscript | InlineFormat.Subscript;

    public static ImmutableArray<InlineFormat> Individual { get; } = [ InlineFormat.Bold, InlineFormat.Italic, InlineFormat.Underline, InlineFormat.Strikethrough, InlineFormat.Superscript, InlineFormat.Subscript ];

    public static InlineFormat ForTag( string tag ) => tag switch
    {
        HtmlTags.Bold or HtmlTags.Strong => InlineFormat.Bold,
        HtmlTags.Italic or HtmlTags.Emphasis => InlineFormat.Italic,
        HtmlTags.Underline => InlineFormat.Underline,
        HtmlTags.Strikethrough => InlineFormat.Strikethrough,
        HtmlTags.Superscript => InlineFormat.Superscript,
        HtmlTags.Subscript => InlineFormat.Subscript,
        _ => InlineFormat.None
    };

    internal static string TagFor( InlineFormat format ) => format switch
    {
        InlineFormat.Bold => HtmlTags.Bold,
        InlineFormat.Italic => HtmlTags.Italic,
        InlineFormat.Underline => HtmlTags.Underline,
        InlineFormat.Strikethrough => HtmlTags.Strikethrough,
        InlineFormat.Superscript => HtmlTags.Superscript,
        InlineFormat.Subscript => HtmlTags.Subscript,
        // None is the absence of a format and has no tag; a combination of flags is not one format either.
        InlineFormat.None => throw new ArgumentOutOfRangeException( nameof( format ) ),
        _ => throw new ArgumentOutOfRangeException( nameof( format ) )
    };

    internal static InlineFormat VisualForTag( string tag ) => tag is HtmlTags.Strong or HtmlTags.Emphasis ? InlineFormat.None : ForTag( tag );
}
