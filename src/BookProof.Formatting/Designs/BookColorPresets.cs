using System.Collections.Immutable;
using System.Globalization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>A built-in book palette: its catalog key, which also identifies it in commands, and its five colors.</summary>
public sealed record BookColorPreset( string Key, ImmutableArray<string> Colors )
{
    /// <summary>The palette's name in the current interface language.</summary>
    public string Name => FormattingText.Resources.GetString( Key, CultureInfo.CurrentUICulture ) ?? Key;
}

/// <summary>The palettes Book colors offers for every book, before the book's own custom palettes.</summary>
public static class BookColorPresets
{
    public static ImmutableArray<BookColorPreset> All { get; } =
    [
        new( nameof( FormattingText.BookPaletteOffice ), [ "#ffffff", "#242a31", "#234e78", "#147c91", "#255da5" ] ),
        new( nameof( FormattingText.BookPaletteClassicInk ), [ "#faf5e8", "#3c3028", "#654535", "#9a613e", "#81542f" ] ),
        new( nameof( FormattingText.BookPaletteSlate ), [ "#f3f5f8", "#263340", "#344e69", "#567b98", "#265c92" ] ),
        new( nameof( FormattingText.BookPaletteForest ), [ "#f7faf5", "#273a2c", "#285e42", "#5a8050", "#216b57" ] ),
        new( nameof( FormattingText.BookPaletteBurgundy ), [ "#fffaf8", "#38262b", "#78394d", "#a35f70", "#923951" ] ),
        new( nameof( FormattingText.BookPaletteMonochrome ), [ "#ffffff", "#242424", "#181818", "#626262", "#424242" ] ),
        new( nameof( FormattingText.BookPaletteOcean ), [ "#f1f8fa", "#173847", "#205e78", "#3b889c", "#176c91" ] ),
        new( nameof( FormattingText.BookPaletteSandstone ), [ "#f7edda", "#493d2f", "#765329", "#a17040", "#82531c" ] )
    ];

    public static IEnumerable<string> Names => All.Select( preset => preset.Name );
}
