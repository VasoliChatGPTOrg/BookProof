using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>A family the profile asks a CSS generic family keyword to stand for.</summary>
/// <param name="Keyword">The generic family keyword: <c>serif</c>, <c>sans-serif</c> or <c>monospace</c>.</param>
/// <param name="Family">The family to use for it.</param>
/// <param name="Stated">Whether the profile states the family; a default that is not installed is passed over without a warning.</param>
public readonly record struct PrintGenericFont( string Keyword, string Family, bool Stated );

/// <summary>
/// The font settings of a print profile for the print engine (#447): the body font and its fallback, the base size with
/// the rescaling of the book's absolute sizes, the monospace size, the families of the generic keywords, and ligatures.
/// <list type="bullet">
/// <item>The book is preserved unless the profile overrides it, as for the paragraph settings: a stated body font or
/// base size is an important user declaration, the default a normal declaration on the root element.</item>
/// <item>A stated base size is the root font size. Unless the profile preserves source sizes, the book's absolute font
/// sizes are rescaled to it by <see cref="Scale"/>; preserved, they stay as the book states them.</item>
/// <item>The body font is followed by the default generic family, so text the font has no glyphs for and a font that is
/// not installed fall back within the same kind of face.</item>
/// <item>Shaping ligatures switched off are a declaration, and <see cref="PrintStylePolicy"/> takes those a book asks for by
/// tag out of its styles (#688); Unicode ligature characters are text, and <see cref="DecomposesLigatures"/> asks the layout
/// to print their letters instead, without changing the book.</item>
/// <item>The engine always embeds the fonts a PDF uses, as subsets. A profile that switches embedding or subsetting off
/// asks for something the engine cannot do, and <see cref="EmbeddingNotAdjustable"/> reports it.</item>
/// </list>
/// </summary>
public sealed record PrintFontStyle( string Css, PrintFontScale? Scale, ImmutableArray<PrintGenericFont> GenericFonts, ImmutableArray<string> StatedFamilies, bool DecomposesLigatures,
    bool SizeScaleNotValid, bool EmbeddingNotAdjustable )
{
    /// <summary>
    /// Issue #592 (font-size mapping of legacy cases): the sizes of HTML's legacy <c>font</c> element, whose <c>size</c>
    /// attribute the engine does not read. Each size from 1 to 7, and each relative size from <c>+0</c> to <c>+6</c> and
    /// <c>-0</c> to <c>-6</c> taken from 3, is the absolute-size keyword the HTML Standard maps it to, rescaled where the
    /// profile rescales the book. They are normal declarations without specificity (<c>:where</c>), so any rule of the book
    /// for the element wins, as over a presentational hint.
    /// </summary>
    public string LegacySizeCss { get; private init; } = "";

    /// <summary>
    /// Issue #447 ("test mixed scripts, inline emphasis, relative sizes"): where the profile states no monospace size, code within a line follows the text around it,
    /// in the proportion of the default monospace size to the default base size, so it is large in a heading and small in a note, and monospace text within
    /// monospace text keeps its size: a rule of the book for <c>pre</c> holds for the <c>code</c> in it. Empty where the profile states the size.
    /// </summary>
    public string InlineMonospaceCss { get; private init; } = "";

    /// <summary>
    /// Issue #447 (the book is preserved unless the profile overrides it): the size in points of the keyword <c>medium</c>, around which the engine sets the other size
    /// keywords as reading systems do. It is the base size, or the CSS initial size where the book states its own, as its keywords do not follow that one.
    /// </summary>
    public decimal MediumSizePoints { get; private init; } = PrintFontScale.InitialSizePoints;

    private const string FontKey = "font", SizeKey = "size", PreserveSizeKey = "preserveSize", SizeScaleKey = "sizeMap", FallbackKey = "fallback", MonoSizeKey = "monoSize";
    private const string EmbedFamilyKey = "embedFamily", EmbedAllKey = "embedAll", SubsetKey = "subsetFonts", UnicodeLigaturesKey = "keepLigatures", ShapingLigaturesKey = "fontLigatures";

    private const string PointUnit = "pt", Everything = "*", FontVariantLigatures = "font-variant-ligatures", NoLigatures = "none", NoFeatures = "normal";

    /// <summary>The names of the property that states the features of a font by their tags; the engine reads the prefixed ones as the same property.</summary>
    private static readonly ImmutableArray<string> FeatureProperties = [ "font-feature-settings", "-webkit-font-feature-settings", "-moz-font-feature-settings" ];

    /// <summary>The features <c>font-variant-ligatures: none</c> switches off. Required ligatures are not among them, because some scripts cannot be read without.</summary>
    private static readonly ImmutableArray<string> LigatureFeatures = [ "liga", "clig", "dlig", "hlig", "calt" ];

    /// <summary>The legacy sizes from 1 to 7 start at <c>x-small</c>, the second keyword, and 3 is <c>medium</c>.</summary>
    private const int LegacySizeKeywordOffset = 1, LegacyMediumSize = 3, LegacyLargestSize = 7;

    /// <summary>The elements whose text is set in the monospace size.</summary>
    private const string MonospaceElements = "pre, code, kbd, samp, tt";

    /// <summary>The monospace elements within a line, and those within monospace text.</summary>
    private const string InlineMonospaceElements = "code, kbd, samp, tt", NestedMonospaceElements = $":is({MonospaceElements}) :is({InlineMonospaceElements})";

    private const string Inherited = "inherit";

    /// <summary>The generic family keywords the profile maps, each with the setting that names its family.</summary>
    private static readonly ImmutableArray<( string Key, string Keyword )> GenericKeys = [ ( "serif", "serif" ), ( "sans", "sans-serif" ), ( "mono", "monospace" ) ];

    /// <summary>Whether a setting names one font family: the body font, a family of a generic keyword or the family to embed (#592).</summary>
    public static bool NamesFamily( PrintSettingDefinition definition )
    {
        ArgumentNullException.ThrowIfNull( definition );
        return definition.Key is FontKey or EmbedFamilyKey || GenericKeys.Any( generic => generic.Key == definition.Key );
    }

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
    [
        FontKey, SizeKey, PreserveSizeKey, SizeScaleKey, .. GenericKeys.Select( generic => generic.Key ), MonoSizeKey, FallbackKey, EmbedFamilyKey, EmbedAllKey, SubsetKey, UnicodeLigaturesKey,
        ShapingLigaturesKey
    ];

    /// <summary>The Unicode ligature characters and the letters each stands for.</summary>
    private static ImmutableArray<( char Ligature, string Letters )> UnicodeLigatures { get; } =
        [ ( 'ﬀ', "ff" ),
            ( 'ﬁ', "fi" ),
            ( 'ﬂ', "fl" ),
            ( 'ﬃ', "ffi" ),
            ( 'ﬄ', "ffl" ),
            ( 'ﬅ', "st" ),
            ( 'ﬆ', "st" ) ];

    /// <summary>The font style of a profile for a book whose CSS states what <paramref name="author"/> holds.</summary>
    public static PrintFontStyle Read( PrintProfile profile, PrintAuthorStyle author )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( author );
        var rules = new List<string>();
        var statedFamilies = ImmutableArray.CreateBuilder<string>();
        var fallback = PrintProfiles.Value( profile, FallbackKey ).Text;
        var font = PrintUserCss.Resolve( profile, author, FontKey );
        if ( font.Origin != PrintSettingOrigin.Document )
        {
            var stated = font.Origin == PrintSettingOrigin.Profile;
            var families = font.Value.Text == fallback ? fallback : FamilyName( font.Value.Text ) + ", " + fallback;
            rules.Add( PrintUserCss.Rule( stated ? PrintUserCss.BodyText : PrintUserCss.Root, CssProperties.FontFamily, families, stated ) );
            if ( stated )
            {
                statedFamilies.Add( font.Value.Text );
            }
        }

        var scaleSizes = PrintFontScale.ParseScale( PrintProfiles.Value( profile, SizeScaleKey ).Text );
        PrintFontScale? scale = null;
        var size = PrintUserCss.Resolve( profile, author, SizeKey );
        if ( size.Origin != PrintSettingOrigin.Document )
        {
            var stated = size.Origin == PrintSettingOrigin.Profile;
            rules.Add( PrintUserCss.Rule( PrintUserCss.Root, CssProperties.FontSize, Points( size.Value.Number ), stated ) );
            if ( stated && !PrintProfiles.Value( profile, PreserveSizeKey ).Flag )
            {
                var defaultSizes = PrintFontScale.ParseScale( PrintSettingRegistry.Find( SizeScaleKey )!.Default.Text )!.Value;
                scale = new( author.Value( SizeKey )?.Number ?? PrintFontScale.InitialSizePoints, scaleSizes ?? defaultSizes );
            }
        }

        rules.Add( PrintUserCss.Rule( MonospaceElements, CssProperties.FontSize, Points( PrintProfiles.Value( profile, MonoSizeKey ).Number ), PrintProfiles.States( profile, MonoSizeKey ) ) );
        if ( !PrintProfiles.Value( profile, ShapingLigaturesKey ).Flag )
        {
            rules.Add( PrintUserCss.Rule( Everything, FontVariantLigatures, NoLigatures, true ) );
        }

        var generics = GenericKeys
            .Select( generic => new PrintGenericFont( generic.Keyword, PrintProfiles.Value( profile, generic.Key ).Text, PrintProfiles.States( profile, generic.Key ) ) )
            .Where( generic => generic.Family != generic.Keyword )
            .ToImmutableArray();
        statedFamilies.AddRange( generics.Where( generic => generic.Stated ).Select( generic => generic.Family ) );
        if ( PrintProfiles.Value( profile, EmbedFamilyKey ).Text.Trim() is { Length: > 0 } embedded )
        {
            statedFamilies.Add( embedded );
        }

        return new( string.Join( " ", rules ),
            scale,
            generics,
            [ .. statedFamilies.Where( family => !IsGeneric( family ) ).Distinct( StringComparer.OrdinalIgnoreCase ) ],
            !PrintProfiles.Value( profile, UnicodeLigaturesKey ).Flag,
            scaleSizes is null,
            !PrintProfiles.Value( profile, EmbedAllKey ).Flag || !PrintProfiles.Value( profile, SubsetKey ).Flag )
        {
            LegacySizeCss = LegacySizes( scale ),
            InlineMonospaceCss = PrintProfiles.States( profile, MonoSizeKey ) ? "" : InlineMonospace(),
            MediumSizePoints = scale is null && author.Value( SizeKey ) is not null ? PrintFontScale.InitialSizePoints : size.Value.Number
        };
    }

    /// <summary>Whether the profile keeps the ligatures and contextual forms the fonts bring.</summary>
    internal static bool KeepsShapingLigatures( PrintProfile profile ) => PrintProfiles.Value( profile, ShapingLigaturesKey ).Flag;

    /// <summary>
    /// Issue #688: the value of a declaration of the book without the ligatures it asks for by tag, or null for any other declaration. CSS applies
    /// <c>font-feature-settings</c> after <c>font-variant-ligatures</c>, important or not (CSS Fonts 4, section 7.2), so a profile that switches shaping
    /// ligatures off has to take these out of the book's own settings.
    /// </summary>
    internal static string? WithoutLigatureFeatures( string property, string value )
    {
        if ( !FeatureProperties.Contains( property ) )
            return null;
        string[] stated = [ .. InlineStyle.SplitTopLevel( value, ',' ) ];
        string[] kept = [ .. stated.Where( setting => !LigatureFeatures.Any( tag => setting.StartsWith( $"\"{tag}\"", StringComparison.Ordinal ) || setting.StartsWith( $"'{tag}'", StringComparison.Ordinal ) ) ) ];
        if ( kept.Length == stated.Length )
            return null;
        return kept.Length > 0 ? string.Join( ", ", kept ) : NoFeatures;
    }

    /// <summary>The rules that size monospace text by the text around it, without specificity so the book's rules win.</summary>
    private static string InlineMonospace()
    {
        var proportion = PrintSettingRegistry.Find( MonoSizeKey )!.Default.Number / PrintSettingRegistry.Find( SizeKey )!.Default.Number;
        return PrintUserCss.Rule( InlineMonospaceElements, CssProperties.FontSize, proportion.ToString( "0.####", CultureInfo.InvariantCulture ) + "em", false )
            + " " + PrintUserCss.Rule( NestedMonospaceElements, CssProperties.FontSize, Inherited, false );
    }

    /// <summary>The rules that size the legacy <c>font</c> element by its <c>size</c> attribute, one rule for each size it can stand for.</summary>
    private static string LegacySizes( PrintFontScale? scale )
    {
        var written = Enumerable.Range( 1, LegacyLargestSize )
            .Select( size => ( Value: size.ToString( CultureInfo.InvariantCulture ), Size: size ) )
            .Concat( Enumerable.Range( 0, LegacyLargestSize )
                .SelectMany( step => new[]
                {
                    ( Value: "+" + step.ToString( CultureInfo.InvariantCulture ), Size: Math.Min( LegacyMediumSize + step, LegacyLargestSize ) ),
                    ( Value: "-" + step.ToString( CultureInfo.InvariantCulture ), Size: Math.Max( LegacyMediumSize - step, 1 ) )
                } ) );
        return string.Join( " ",
            written
                .GroupBy( entry => entry.Size )
                .OrderBy( group => group.Key )
                .Select( group => LegacySizeRule( group.Key, group.Select( entry => entry.Value ), scale ) ) );
    }

    /// <summary>The rule for the attribute values that stand for one legacy size, without specificity so the book's rules win.</summary>
    private static string LegacySizeRule( int size, IEnumerable<string> values, PrintFontScale? scale )
    {
        var keyword = PrintFontScale.Keywords[ size - 1 + LegacySizeKeywordOffset ];
        var selectors = string.Join( ", ", values.Select( value => $"font[size=\"{value}\"]" ) );
        return PrintUserCss.Rule( selectors, CssProperties.FontSize, scale?.Rescale( keyword ) ?? keyword, false );
    }

    /// <summary>The text with the letters of each Unicode ligature character in its place.</summary>
    public static string DecomposeLigatures( string text )
    {
        ArgumentNullException.ThrowIfNull( text );
        return UnicodeLigatures.Aggregate( text, ( current, entry ) => current.Replace( entry.Ligature.ToString(), entry.Letters, StringComparison.Ordinal ) );
    }

    private static bool IsGeneric( string family ) => GenericKeys.Any( generic => generic.Keyword == family );

    /// <summary>A family as CSS names it: a generic keyword as it is, any other name quoted.</summary>
    private static string FamilyName( string family ) => IsGeneric( family ) ? family : "\"" + family.Replace( "\\", @"\\", StringComparison.Ordinal ).Replace( "\"", "\\\"", StringComparison.Ordinal ) + "\"";

    private static string Points( decimal size ) => size.ToString( "0.####", CultureInfo.InvariantCulture ) + PointUnit;
}
