using System.Text;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// The fonts that draw the interface in each script (#521). The bundled Inter covers Latin, Cyrillic and Greek everywhere.
/// The other scripts name the interface fonts that Windows, macOS and iOS, and Android and Linux install, in this order; a
/// system that has none of them is asked for any font with the character. docs/design/localization.md holds the table.
/// </summary>
public static class InterfaceFonts
{
    private const string Bundled = "fonts:Inter#Inter";

    /// <summary>The interface font of a script, which starts with the bundled one so that Latin text looks alike everywhere.</summary>
    public static FontFamily Family( InterfaceScript script ) => Installed( script ) is { } families ? new( Bundled + ", " + families ) : FontFamily.Default;

    /// <summary>Whether this device has a glyph for every letter of the language's own name.</summary>
    public static bool CanDraw( InterfaceLocale locale )
    {
        var family = Family( locale.Script );
        return locale.Name.EnumerateRunes().Where( Rune.IsLetter ).All( letter => HasGlyph( family, letter.Value ) );
    }

    private static bool HasGlyph( FontFamily family, int character ) =>
        FontManager.Current.TryGetGlyphTypeface( new( family ), out var face ) && face.CharacterToGlyphMap.ContainsGlyph( character )
        || FontManager.Current.TryMatchCharacter( character, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, family, null, out var match )
        && FontManager.Current.TryGetGlyphTypeface( match, out var found ) && found.CharacterToGlyphMap.ContainsGlyph( character );

    /// <summary>The installed fonts that draw a script, or null when the bundled font does.</summary>
    internal static string? Installed( InterfaceScript script ) => script switch
    {
        InterfaceScript.Latin or InterfaceScript.Cyrillic or InterfaceScript.Greek => null,
        InterfaceScript.Armenian => "Segoe UI, Mshtakan, Noto Sans Armenian, DejaVu Sans",
        InterfaceScript.Georgian => "Segoe UI, Helvetica Neue, Noto Sans Georgian, DejaVu Sans",
        InterfaceScript.Coptic => "Segoe UI Historic, Noto Sans Coptic",
        InterfaceScript.Arabic => "Segoe UI, Geeza Pro, Noto Naskh Arabic UI, Noto Sans Arabic, DejaVu Sans",
        InterfaceScript.Hebrew => "Segoe UI, Arial Hebrew, Noto Sans Hebrew, DejaVu Sans",
        InterfaceScript.Syriac => "Segoe UI Historic, Noto Sans Syriac",
        InterfaceScript.Devanagari => "Nirmala UI, Kohinoor Devanagari, Noto Sans Devanagari UI, Noto Sans Devanagari",
        InterfaceScript.Bengali => "Nirmala UI, Kohinoor Bangla, Noto Sans Bengali UI, Noto Sans Bengali",
        InterfaceScript.Gujarati => "Nirmala UI, Kohinoor Gujarati, Noto Sans Gujarati UI, Noto Sans Gujarati",
        InterfaceScript.Tamil => "Nirmala UI, Tamil Sangam MN, Noto Sans Tamil UI, Noto Sans Tamil",
        InterfaceScript.Telugu => "Nirmala UI, Kohinoor Telugu, Noto Sans Telugu UI, Noto Sans Telugu",
        InterfaceScript.Kannada => "Nirmala UI, Noto Sans Kannada, Kannada Sangam MN, Noto Sans Kannada UI",
        InterfaceScript.Tibetan => "Microsoft Himalaya, Kailasa, Noto Serif Tibetan",
        InterfaceScript.Thai => "Leelawadee UI, Thonburi, Noto Sans Thai UI, Noto Sans Thai, Loma",
        InterfaceScript.Ethiopic => "Ebrima, Kefa, Noto Sans Ethiopic",
        InterfaceScript.Korean => "Malgun Gothic, Apple SD Gothic Neo, Noto Sans CJK KR, Noto Sans KR",
        InterfaceScript.Japanese => "Yu Gothic UI, Hiragino Sans, Noto Sans CJK JP, Noto Sans JP, IPAPGothic",
        InterfaceScript.SimplifiedChinese => "Microsoft YaHei UI, PingFang SC, Noto Sans CJK SC, Noto Sans SC, WenQuanYi Zen Hei",
        InterfaceScript.TraditionalChinese => "Microsoft JhengHei UI, PingFang TC, Noto Sans CJK TC, Noto Sans TC, WenQuanYi Zen Hei",
        _ => throw new ArgumentOutOfRangeException( nameof( script ), script, null )
    };
}
