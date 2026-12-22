using InlineEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Formatting;

/// <summary>The commands that give the selected text a format, remove it or carry it to another place.</summary>
public static class InlineFormattingCommands
{
    private const string Bold = "bold";
    private const string Italic = "italic";
    private const string Underline = "underline";
    private const string Strikethrough = "strikethrough";
    public const string Superscript = "script-super";
    public const string Subscript = "script-sub";
    public const string Clear = "clear-formatting";
    public const string Copy = "copy-formatting";
    public const string Apply = "apply-formatting";

    public static ImmutableArray<InlineEntry> Toggles { get; } = [
        ( Bold, nameof( FormattingText.Bold ), "bold" ),
        ( Italic, nameof( FormattingText.Italic ), "italic" ),
        ( Underline, nameof( FormattingText.Underline ), "underline" ),
        ( Strikethrough, nameof( FormattingText.Strikethrough ), "strikethrough" )
    ];

    public static ImmutableArray<InlineEntry> Removal { get; } = [
        ( Clear, nameof( FormattingText.ClearInlineFormatting ), "clear-formatting" )
    ];

    public static ImmutableArray<InlineEntry> Painter { get; } = [
        ( Copy, nameof( FormattingText.CopyInlineFormatting ), "copy" ),
        ( Apply, nameof( FormattingText.ApplyCopiedInlineFormatting ), "typography" )
    ];

    public static ImmutableArray<InlineEntry> Scripts { get; } = [
        ( Subscript, nameof( FormattingText.RibbonSubscript ), "subscript" ),
        ( Superscript, nameof( FormattingText.RibbonSuperscript ), "superscript" )
    ];

    /// <summary>The six toggles in the order of the formatting controls and their keyboard handling.</summary>
    internal static ImmutableArray<( string Id, InlineFormat Format )> Formats { get; } = [
        ( Bold, InlineFormat.Bold ),
        ( Italic, InlineFormat.Italic ),
        ( Underline, InlineFormat.Underline ),
        ( Strikethrough, InlineFormat.Strikethrough ),
        ( Superscript, InlineFormat.Superscript ),
        ( Subscript, InlineFormat.Subscript )
    ];

    public static ImmutableArray<string> ToggleIds { get; } = [ .. Formats.Select( toggle => toggle.Id ) ];

    public static ImmutableArray<string> CharacterIds { get; } = [ Clear, Copy, Apply ];

    public static ConsoleKey? Shortcut( string id ) => id switch
    {
        Bold => ConsoleKey.B,
        Italic => ConsoleKey.I,
        Underline => ConsoleKey.U,
        _ => null
    };
}
