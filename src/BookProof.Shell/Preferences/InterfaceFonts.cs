using System.Text;
using Avalonia.Media.Fonts;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// The fonts that draw the interface in each script (#521). The application carries a font for every script, so no language
/// depends on the device. The Chinese, Japanese and Korean ones are large: such a script uses the interface font of the
/// system where there is one, and otherwise a file of the host, which a browser fetches only then.
/// docs/design/localization.md holds the table.
/// </summary>
public static class InterfaceFonts
{
    private const string Latin = "fonts:Inter#Inter", Carried = "fonts:BookProof", CarriedNames = "fonts:BookProofNames", Files = "fonts:BookProofFiles";
    private const string Assets = "avares://BookProof.UI/Assets/Fonts/", FamilySeparator = ", ";

    /// <summary>What Inter lacks in every script: Old Church Slavonic letters, and the lines and arrows in the texts of the interface.</summary>
    private const string Supplement = Carried + "#Noto Sans, " + Assets + "#DejaVu Sans Mono";

    /// <summary>A font that is too large to load for everybody: its family, its file and the interface fonts that systems install.</summary>
    private sealed record LargeFont( string Family, string File, string Installed );

    /// <summary>The fonts loaded from files of the host while the application runs.</summary>
    private sealed class LoadedFonts : FontCollectionBase
    {
        public override Uri Key { get; } = new( Files );
    }

    private static LoadedFonts _loaded = new();

    /// <summary>Opens a font file that the host carries or fetches; null where the host relies on the fonts of its system.</summary>
    public static Func<string, Task<Stream>>? OpenFile { get; set; }

    /// <summary>Gives the font manager of the application the fonts that it carries, and a place for the large ones.</summary>
    public static void Register( FontManager fonts )
    {
        _loaded = new();
        fonts.AddFontCollection( new EmbeddedFontCollection( new( Carried ), new( Assets + "Interface" ) ) );
        fonts.AddFontCollection( new EmbeddedFontCollection( new( CarriedNames ), new( Assets + "LanguageNames" ) ) );
        fonts.AddFontCollection( _loaded );
    }

    /// <summary>The interface font of a script, which starts with the Latin one so that Latin text looks alike everywhere.</summary>
    public static FontFamily Family( InterfaceScript script ) => Compose( Large( script ) is { } font
        ? font.Installed + FamilySeparator + Files + "#" + font.Family
        : CarriedFamily( script ) is { } family ? Carried + "#" + family : null );

    /// <summary>The font of a language's own name, which is there before the font of its script is.</summary>
    public static FontFamily NameFamily( InterfaceScript script ) => Large( script ) is { } font ? Compose( CarriedNames + "#" + font.Family ) : Family( script );

    private static FontFamily Compose( string? families ) => new( string.Join( FamilySeparator, new[] { Latin, families, Supplement }.OfType<string>() ) );

    /// <summary>Whether this device can draw the interface in a language, if need be after its font is loaded.</summary>
    public static bool CanDraw( InterfaceLocale locale ) => OpenFile is not null || IsReady( locale );

    /// <summary>Whether everything that draws the interface in a language is there.</summary>
    public static bool IsReady( InterfaceLocale locale ) => Large( locale.Script ) is not { } font
        || Draws( _loaded, font.Family, locale.Name )
        || font.Installed.Split( FamilySeparator ).Any( family => Draws( FontManager.Current.SystemFonts, family, locale.Name ) );

    /// <summary>Loads the font of a language where neither the application nor the system has it yet.</summary>
    public static async Task PrepareAsync( InterfaceLocale locale )
    {
        if ( OpenFile is null || IsReady( locale ) || Large( locale.Script ) is not { } font )
            return;

        await using var file = await OpenFile( font.File );
        using MemoryStream content = new();
        await file.CopyToAsync( content );
        content.Position = 0;
        if ( !_loaded.TryAddGlyphTypeface( content, out _ ) )
        {
            throw new InvalidDataException( font.File );
        }
    }

    private static bool Draws( IFontCollection fonts, string family, string text ) =>
        fonts.TryGetGlyphTypeface( family, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, out var face )
        && text.EnumerateRunes().Where( Rune.IsLetter ).All( letter => face.CharacterToGlyphMap.ContainsGlyph( letter.Value ) );

    private static LargeFont? Large( InterfaceScript script ) => script switch
    {
        InterfaceScript.Korean => new( "Noto Sans CJK KR", "NotoSansKR-Regular.otf", "Malgun Gothic, Apple SD Gothic Neo, Noto Sans CJK KR, Noto Sans KR" ),
        InterfaceScript.Japanese => new( "Noto Sans CJK JP", "NotoSansJP-Regular.otf", "Yu Gothic UI, Hiragino Sans, Noto Sans CJK JP, Noto Sans JP, IPAPGothic" ),
        InterfaceScript.SimplifiedChinese => new( "Noto Sans CJK SC", "NotoSansSC-Regular.otf", "Microsoft YaHei UI, PingFang SC, Noto Sans CJK SC, Noto Sans SC, WenQuanYi Zen Hei" ),
        InterfaceScript.TraditionalChinese => new( "Noto Sans CJK TC", "NotoSansTC-Regular.otf", "Microsoft JhengHei UI, PingFang TC, Noto Sans CJK TC, Noto Sans TC, WenQuanYi Zen Hei" ),
        _ => null
    };

    /// <summary>The carried font of a script, or null when Inter draws it.</summary>
    private static string? CarriedFamily( InterfaceScript script ) => script switch
    {
        InterfaceScript.Latin or InterfaceScript.Cyrillic or InterfaceScript.Greek => null,
        InterfaceScript.Armenian => "Noto Sans Armenian",
        InterfaceScript.Georgian => "Noto Sans Georgian",
        InterfaceScript.Coptic => "Noto Sans Coptic",
        InterfaceScript.Arabic => "Noto Sans Arabic UI",
        InterfaceScript.Hebrew => "Noto Sans Hebrew",
        InterfaceScript.Syriac => "Noto Sans Syriac",
        InterfaceScript.Devanagari => "Noto Sans Devanagari UI",
        InterfaceScript.Bengali => "Noto Sans Bengali UI",
        InterfaceScript.Gujarati => "Noto Sans Gujarati UI",
        InterfaceScript.Tamil => "Noto Sans Tamil UI",
        InterfaceScript.Telugu => "Noto Sans Telugu UI",
        InterfaceScript.Kannada => "Noto Sans Kannada UI",
        InterfaceScript.Tibetan => "Noto Serif Tibetan",
        InterfaceScript.Thai => "Noto Sans Thai UI",
        InterfaceScript.Ethiopic => "Noto Sans Ethiopic",
        _ => throw new ArgumentOutOfRangeException( nameof( script ), script, null )
    };
}
