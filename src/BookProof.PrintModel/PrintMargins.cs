namespace Vipl.BookProof.PrintModel;

/// <summary>
/// A margin preset a profile names in its <c>margin</c> setting, in whole micrometers. The edges are those of an odd page
/// of a book bound on the left: for a mirrored preset the left edge is the inside one and the right edge the outside one,
/// so the two swap on an even page and on an odd page bound on the right; the edges of a preset that is not mirrored stay
/// where they are on every page.
/// </summary>
public sealed record PrintMarginPreset( string Id, long Top, long Right, long Bottom, long Left, bool Mirrored );

/// <summary>The margins of one page, in whole micrometers from each edge of the trim.</summary>
public readonly record struct PrintPageMargins( long Top, long Right, long Bottom, long Left );

/// <summary>
/// The margin presets of the V17 page setup and the margins they give each page. The binding gutter is added to the
/// inside edge of a mirrored preset and to the bound edge of any other one. The odd/even shift (#416) then moves the text
/// area of odd pages right and of even pages left by the same amount, so the margins of a page can come out negative.
/// </summary>
public static class PrintMargins
{
    /// <summary>The key of the profile setting that names the preset.</summary>
    public const string SettingKey = "margin";

    private const string GutterKey = "gutter";
    private const string BindingKey = "binding";
    private const string OddEvenShiftKey = "oddEven";
    private const string RightBinding = "right";
    private const long MicrometersPerMillimeter = 1_000;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ SettingKey, GutterKey, BindingKey, OddEvenShiftKey ];

    private static ImmutableArray<PrintMarginPreset> Presets { get; } =
    [
        new( "normal", 25_400, 25_400, 25_400, 25_400, false ),
        new( "narrow", 12_700, 12_700, 12_700, 12_700, false ),
        new( "moderate", 25_400, 19_050, 25_400, 19_050, false ),
        new( "wide", 25_400, 50_800, 25_400, 50_800, false ),
        new( "mirrored-book", 18_000, 16_000, 22_000, 23_000, true ),
        new( "book-compact", 12_000, 12_000, 16_000, 18_000, true ),
        new( "book-generous", 24_000, 22_000, 30_000, 30_000, true ),
        new( "borderless", 0, 0, 0, 0, false )
    ];

    /// <summary>Whether the profile binds the book on its right edge, so that its first page is a left-hand page.</summary>
    public static bool BoundRight( PrintProfile profile ) => PrintProfiles.Value( profile, BindingKey ).Text == RightBinding;

    /// <summary>The preset with this identifier, or null.</summary>
    private static PrintMarginPreset? Find( string id ) => Presets.FirstOrDefault( preset => preset.Id == id );

    /// <summary>The preset the profile names, or null when its <c>margin</c> setting names none of the presets.</summary>
    public static PrintMarginPreset? Preset( PrintProfile profile ) => Find( PrintProfiles.Value( profile, SettingKey ).Text );

    /// <summary>The preset the <c>margin</c> setting has by default.</summary>
    public static PrintMarginPreset Default { get; } = Find( PrintSettingRegistry.Find( SettingKey )!.Default.Text )!;

    /// <summary>
    /// The margins of an odd page (the first page and every second one after it) or of an even page, with the profile's
    /// gutter, binding edge and odd/even shift. Issue #416 (V17 oddEven: "Positive values move odd pages right and even pages
    /// left"): the shift is added to the left margin of an odd page and taken from its right one, and the reverse on an even page.
    /// </summary>
    public static PrintPageMargins ForPage( PrintMarginPreset preset, PrintProfile profile, bool oddPage )
    {
        var gutter = Micrometers( profile, GutterKey );
        var shift = oddPage ? Micrometers( profile, OddEvenShiftKey ) : - Micrometers( profile, OddEvenShiftKey );
        var boundRight = BoundRight( profile );

        // A mirrored page has its inside edge at the binding: the left edge of an odd page bound on the left.
        var swapped = preset.Mirrored && oddPage == boundRight;
        var ( left, right ) = swapped ? ( preset.Right, preset.Left ) : ( preset.Left, preset.Right );
        var gutterOnLeft = preset.Mirrored ? oddPage != boundRight : !boundRight;
        return gutterOnLeft
            ? new( preset.Top, right - shift, preset.Bottom, left + gutter + shift )
            : new( preset.Top, right + gutter - shift, preset.Bottom, left + shift );
    }

    private static long Micrometers( PrintProfile profile, string key ) =>
        ( long ) Math.Round( PrintProfiles.Value( profile, key ).Number * MicrometersPerMillimeter, MidpointRounding.AwayFromZero );
}
