using System.Collections.Immutable;
using Vipl.BookProof.Core.Markup;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Modules;
using InlineEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Formatting;

public sealed record InlineFormattingActions( Func<string, InlineFormat, Task> Toggle, Func<Task> Clear, Func<Task> Copy, Func<Task> Apply );

/// <summary>
/// Toggling and clearing need a selected range. Copying needs a content position. Applying needs a captured format first.
/// The editor supplies the live selection and the captured format.
/// </summary>
public sealed class InlineFormattingCommands( Func<string?> editingUnavailable,
    Func<string?> positionUnavailable,
    Func<bool> hasSelection,
    Func<bool> hasCopiedFormat )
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
    public static ImmutableArray<string> ToggleIds { get; } = [ Bold, Italic, Underline, Strikethrough, Superscript, Subscript ];

    public static ImmutableArray<string> CharacterIds { get; } = [ Clear, Copy, Apply ];

    public static ConsoleKey? Shortcut( string id ) => id switch
    {
        Bold => ConsoleKey.B,
        Italic => ConsoleKey.I,
        Underline => ConsoleKey.U,
        _ => null
    };

    public void Register<T>( CommandRegistry<T> router, InlineFormattingActions actions ) where T : ICommandDeclaration
    {
        router.Register( Bold, () => actions.Toggle( Bold, InlineFormat.Bold ), RangeUnavailable );
        router.Register( Italic, () => actions.Toggle( Italic, InlineFormat.Italic ), RangeUnavailable );
        router.Register( Underline, () => actions.Toggle( Underline, InlineFormat.Underline ), RangeUnavailable );
        router.Register( Strikethrough, () => actions.Toggle( Strikethrough, InlineFormat.Strikethrough ), RangeUnavailable );
        router.Register( Superscript, () => actions.Toggle( Superscript, InlineFormat.Superscript ), RangeUnavailable );
        router.Register( Subscript, () => actions.Toggle( Subscript, InlineFormat.Subscript ), RangeUnavailable );
        router.Register( Clear, actions.Clear, RangeUnavailable );
        router.Register( Copy, actions.Copy, positionUnavailable );
        router.Register( Apply, actions.Apply, ApplyUnavailable );
    }

    public string? RangeUnavailable() => editingUnavailable() ?? ( hasSelection() ? null : FormattingText.SelectTextForInlineFormatting );

    private string? ApplyUnavailable() => hasCopiedFormat() ? RangeUnavailable() : FormattingText.CopyInlineFormattingFirst;
}
