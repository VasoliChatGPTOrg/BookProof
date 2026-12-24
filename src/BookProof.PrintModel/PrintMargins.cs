using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// A margin preset a profile names in its <c>margin</c> setting, in whole micrometers. The edges are those of an odd page
/// of a book bound on the left: for a mirrored preset the left edge is the inside one and the right edge the outside one,
/// so the two swap on an even page and on an odd page bound on the right; the edges of a preset that is not mirrored stay
/// where they are on every page.
/// </summary>
public sealed record PrintMarginPreset( string Id, long Top, long Right, long Bottom, long Left, bool Mirrored )
{
    /// <summary>
    /// The equal parts the page is divided into where the edges count such parts of its width and height instead of
    /// micrometers (#416: "proportional/classical book design presets only with documented formula"); zero for stated lengths.
    /// </summary>
    public int PageParts { get; init; }

    /// <summary>The widest edge, as a length or in parts of the page.</summary>
    public long Widest => Math.Max( Math.Max( Top, Bottom ), Math.Max( Left, Right ) );

    /// <summary>The margins as lengths on a page of this size: a proportional preset resolved, any other as it is.</summary>
    public PrintMarginPreset On( long pageWidthMicrometers, long pageHeightMicrometers ) => PageParts == 0 ? this : this with
    {
        Top = Top * pageHeightMicrometers / PageParts,
        Right = Right * pageWidthMicrometers / PageParts,
        Bottom = Bottom * pageHeightMicrometers / PageParts,
        Left = Left * pageWidthMicrometers / PageParts,
        PageParts = 0
    };
}

/// <summary>The margins of one page, in whole micrometers from each edge of the trim.</summary>
public readonly record struct PrintPageMargins( long Top, long Right, long Bottom, long Left )
{
    public long Narrowest => Math.Min( Math.Min( Top, Bottom ), Math.Min( Left, Right ) );
}

/// <summary>
/// The margin presets of the V17 page setup and the margins they give each page. The binding gutter is added to the
/// inside edge of a mirrored preset and to the bound edge of any other one, or to the top of every page of a book bound
/// there (#416: "gutter value/position"). The odd/even shift (#416) then moves the text area of odd pages right and of
/// even pages left by the same amount, so the margins of a page can come out negative.
/// </summary>
public static class PrintMargins
{
    /// <summary>The key of the profile setting that names the preset.</summary>
    public const string SettingKey = "margin";

    /// <summary>The key of the profile setting that names the edge the book is bound on.</summary>
    public const string BindingKey = "binding";

    private const string GutterKey = "gutter";
    private const string GutterPositionKey = "gutterPosition";
    private const string OddEvenShiftKey = "oddEven";
    private const string LeftBinding = "left", RightBinding = "right";
    private const string TopPosition = "top";
    private const long MicrometersPerMillimeter = 1_000;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ SettingKey, GutterKey, GutterPositionKey, BindingKey, OddEvenShiftKey ];

    /// <summary>The prefix of a margin value that states its own edges rather than naming a preset (#416).</summary>
    private const string CustomPrefix = "custom:";

    /// <summary>The suffix of a custom margin value whose left and right edges are the inside and outside ones.</summary>
    private const string MirroredSuffix = "mirrored";

    /// <summary>The widest edge a custom margin may state: 200 mm, more than half of an A3 page's width.</summary>
    public const long MaximumCustomEdgeMicrometers = 200_000;

    private const char CustomSeparator = ',';

    /// <summary>
    /// The presets (#416). They are conventions, not ISO margin standards. Normal, narrow, moderate and wide are the values
    /// of Word's margin gallery; office-2003 is its "Office 2003 Default" (1 in top and bottom, 1.25 in sides) and
    /// word-mirrored its "Mirrored" (1 in top, bottom and outside, 1.25 in inside). The metric presets are symmetric at
    /// the millimeters they name. The book presets are BookProof's own binding-oriented text blocks.
    /// classical-ninths is the construction of J. A. van de Graaf that Jan Tschichold made known: one ninth of the page's
    /// width inside and two ninths outside, one ninth of its height at the top and two ninths at the bottom, so the text area
    /// has the proportions of the page ("Canons of page construction", Wikipedia, read 2026-12-22, which also says that its
    /// use by early printers is a reconstruction). thesis-bound is what graduate schools ask of a bound thesis, such as the
    /// University of Missouri ("Body Format for Thesis or Dissertation", read 2026-12-22): 1.5 in at the left, 1 in on the
    /// other sides. A manuscript of 1 in on every side is the normal preset.
    /// </summary>
    public static ImmutableArray<PrintMarginPreset> All { get; } =
    [
        new( "normal", 25_400, 25_400, 25_400, 25_400, false ),
        new( "narrow", 12_700, 12_700, 12_700, 12_700, false ),
        new( "moderate", 25_400, 19_050, 25_400, 19_050, false ),
        new( "wide", 25_400, 50_800, 25_400, 50_800, false ),
        new( "office-2003", 25_400, 31_750, 25_400, 31_750, false ),
        new( "word-mirrored", 25_400, 25_400, 25_400, 31_750, true ),
        new( "metric-5", 5_000, 5_000, 5_000, 5_000, false ),
        new( "metric-10", 10_000, 10_000, 10_000, 10_000, false ),
        new( "metric-15", 15_000, 15_000, 15_000, 15_000, false ),
        new( "metric-20", 20_000, 20_000, 20_000, 20_000, false ),
        new( "metric-25", 25_000, 25_000, 25_000, 25_000, false ),
        new( "metric-30", 30_000, 30_000, 30_000, 30_000, false ),
        new( "mirrored-book", 18_000, 16_000, 22_000, 23_000, true ),
        new( "book-compact", 12_000, 12_000, 16_000, 18_000, true ),
        new( "book-generous", 24_000, 22_000, 30_000, 30_000, true ),
        new( "classical-ninths", 1, 2, 2, 1, true )
        {
            PageParts = 9
        },
        new( "thesis-bound", 25_400, 25_400, 25_400, 38_100, false ),
        new( "borderless", 0, 0, 0, 0, false )
    ];

    /// <summary>Whether the profile binds the book on its right edge, so that its first page is a left-hand page.</summary>
    public static bool BoundRight( PrintProfile profile ) => PrintProfiles.Value( profile, BindingKey ).Text == RightBinding;

    /// <summary>
    /// The binding edge a book states (#618: <c>page-progression-direction="rtl"</c> orders the pages from right to left): the right
    /// one where the pages of its spine progress from right to left, or null where the book states none.
    /// </summary>
    public static PrintSettingValue? BindingOf( bool pagesProgressRightToLeft ) => pagesProgressRightToLeft ? PrintSettingValue.Of( RightBinding ) : null;

    /// <summary>
    /// The profile as the book is printed with it: the binding edge the book states (<see cref="BindingOf"/>) is stated in it where
    /// the profile leaves the edge open, so that margins, running texts, sheets and spreads are all bound on the same edge.
    /// </summary>
    public static PrintProfile ForBook( PrintProfile profile, BookSnapshot book )
    {
        ArgumentNullException.ThrowIfNull( book );
        var binding = PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( BindingKey )!, BindingOf( book.PagesProgressRightToLeft ) );
        return Bound( profile, binding.Value.Text == RightBinding );
    }

    /// <summary>The profile with its binding on the given edge; the same profile where it is bound there already.</summary>
    internal static PrintProfile Bound( PrintProfile profile, bool right ) =>
        BoundRight( profile ) == right ? profile : PrintProfiles.Set( profile, BindingKey, PrintSettingValue.Of( right ? RightBinding : LeftBinding ) );

    /// <summary>The preset with this identifier, the margins a custom value states, or null.</summary>
    public static PrintMarginPreset? Find( string id ) => All.FirstOrDefault( preset => preset.Id == id ) ?? ParseCustom( id );

    /// <summary>
    /// A margin value with its own edges (#416: "make user presets editable"): <c>custom:top,right,bottom,left</c> in whole
    /// micrometers of an odd page bound on the left, followed by <c>,mirrored</c> when left and right are inside and outside.
    /// </summary>
    public static string Custom( long top, long right, long bottom, long left, bool mirrored )
    {
        var value = CustomPrefix + string.Join( CustomSeparator,
            Edge( top, nameof( top ) ),
            Edge( right, nameof( right ) ),
            Edge( bottom, nameof( bottom ) ),
            Edge( left, nameof( left ) ) );
        return mirrored ? value + CustomSeparator + MirroredSuffix : value;

        static string Edge( long edge, string parameter ) => edge is < 0 or > MaximumCustomEdgeMicrometers
            ? throw new ArgumentOutOfRangeException( parameter, edge, ErrorText.Format( PrintModelText.CustomMarginRange, MaximumCustomEdgeMicrometers ) )
            : edge.ToString( CultureInfo.InvariantCulture );
    }

    /// <summary>The margins a custom value states, or null for any other text or an edge outside the limits.</summary>
    private static PrintMarginPreset? ParseCustom( string value )
    {
        if ( !value.StartsWith( CustomPrefix, StringComparison.Ordinal ) )
            return null;

        var parts = value[ CustomPrefix.Length .. ].Split( CustomSeparator );
        var mirrored = parts is [ _, _, _, _, MirroredSuffix ];
        if ( parts.Length != 4 && !mirrored )
            return null;

        var edges = parts.Take( 4 ).Select( Edge ).ToArray();
        return edges is [ >= 0 and var top, >= 0 and var right, >= 0 and var bottom, >= 0 and var left ] ? new( value, top, right, bottom, left, mirrored ) : null;

        // An edge that is not a whole count of micrometers within the limits reads as -1, which no margin has.
        static long Edge( string text ) =>
            long.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var edge ) && edge <= MaximumCustomEdgeMicrometers ? edge : - 1;
    }

    /// <summary>The preset the profile names, or null when its <c>margin</c> setting names none of the presets.</summary>
    public static PrintMarginPreset? Preset( PrintProfile profile ) => Find( PrintProfiles.Value( profile, SettingKey ).Text );

    /// <summary>The preset the <c>margin</c> setting has by default.</summary>
    public static PrintMarginPreset Default { get; } = Find( PrintSettingRegistry.Find( SettingKey )!.Default.Text )!;

    /// <summary>The strip along the top of every page that a binding there takes, in micrometers; zero for a book bound at its side.</summary>
    public static long TopGutter( PrintProfile profile ) => PrintProfiles.Value( profile, GutterPositionKey ).Text == TopPosition ? Micrometers( profile, GutterKey ) : 0;

    /// <summary>
    /// The margins of an odd page (the first page and every second one after it) or of an even page, with the profile's
    /// gutter, binding edge and odd/even shift. Issue #416 (V17 oddEven: "Positive values move odd pages right and even pages
    /// left"): the shift is added to the left margin of an odd page and taken from its right one, and the reverse on an even page.
    /// </summary>
    /// <param name="preset">The margins as lengths: a proportional preset must be resolved on its page first.</param>
    /// <param name="profile">The profile whose gutter, binding edge and shift apply.</param>
    /// <param name="oddPage">Whether the page is an odd one.</param>
    public static PrintPageMargins ForPage( PrintMarginPreset preset, PrintProfile profile, bool oddPage )
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual( preset.PageParts, 0 );
        var top = preset.Top + TopGutter( profile );
        var gutter = Micrometers( profile, GutterKey ) - TopGutter( profile );
        var shift = oddPage ? Micrometers( profile, OddEvenShiftKey ) : - Micrometers( profile, OddEvenShiftKey );
        var boundRight = BoundRight( profile );

        // A mirrored page has its inside edge at the binding: the left edge of an odd page bound on the left.
        var swapped = preset.Mirrored && oddPage == boundRight;
        var ( left, right ) = swapped ? ( preset.Right, preset.Left ) : ( preset.Left, preset.Right );
        var gutterOnLeft = preset.Mirrored ? oddPage != boundRight : !boundRight;
        return gutterOnLeft
            ? new( top, right - shift, preset.Bottom, left + gutter + shift )
            : new( top, right + gutter - shift, preset.Bottom, left + shift );
    }

    private static long Micrometers( PrintProfile profile, string key ) =>
        ( long ) Math.Round( PrintProfiles.Value( profile, key ).Number * MicrometersPerMillimeter, MidpointRounding.AwayFromZero );
}
