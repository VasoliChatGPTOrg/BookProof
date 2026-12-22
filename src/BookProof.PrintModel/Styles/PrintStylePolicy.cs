using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>The families of properties a print profile takes out of the book's styles.</summary>
[ Flags ]
public enum PrintStyleFilters
{
    None = 0,

    /// <summary><c>font</c> and every <c>font-</c> property.</summary>
    Fonts = 1,

    /// <summary><c>margin</c> and every <c>margin-</c> property.</summary>
    Margins = 2,

    /// <summary><c>padding</c> and every <c>padding-</c> property.</summary>
    Padding = 4,

    /// <summary><c>float</c> and <c>clear</c>, which only means something beside a float.</summary>
    Floats = 8,

    /// <summary><c>color</c> and every property whose name ends in <c>-color</c>.</summary>
    Colors = 16
}

/// <summary>CSS as a print uses it, with how many declarations the profile's filters took out and how shorthands fared.</summary>
/// <param name="Removed">The declarations taken out; a longhand taken out of an expanded shorthand counts as one.</param>
/// <param name="Expanded">The shorthand declarations written as their longhands.</param>
/// <param name="NotExpanded">The known shorthand declarations kept as written because their value could not be split with certainty.</param>
public sealed record PrintStyleText( string Text, int Removed, int Expanded, int NotExpanded )
{
    /// <summary>How many absolute font sizes were rewritten to follow the profile's base size (#447).</summary>
    public int Rescaled { get; init; }

    /// <summary>Issue #587 (element/class-specific minimum line height): how many line heights below the stated minimum were raised to it.</summary>
    public int Raised { get; init; }

    /// <summary>
    /// Issue #587: how many line heights could not be compared with the stated minimum, because they are not stated relative
    /// to the font size or stand in a <c>font</c> shorthand; they are kept as written.
    /// </summary>
    public int NotRaised { get; init; }

    /// <summary>
    /// Issue #587 (unsupported shorthand): how many shorthand declarations keep a colour the colour filter takes out, because
    /// the print does not write them as longhands; they are kept as written.
    /// </summary>
    public int NotFiltered { get; init; }

    /// <summary>Issue #689 (transferred #587 per-rule findings): where the line heights counted by <see cref="NotRaised"/> stand, as offsets in the text the policy read.</summary>
    public ImmutableArray<int> NotRaisedAt { get; init; } = [];

    /// <summary>Issue #689 (transferred #587 per-rule findings): where the shorthands counted by <see cref="NotFiltered"/> stand, as offsets in the text the policy read.</summary>
    public ImmutableArray<int> NotFilteredAt { get; init; } = [];

    /// <summary>Issue #417 (input device profile): how many declarations had their pixel lengths read as the source device's pixels.</summary>
    public int Reinterpreted { get; init; }

    /// <summary>Issue #688: how many declarations asked for ligatures by their tags, which a profile without shaping ligatures takes out of them.</summary>
    public int Unligated { get; init; }

    public bool Changed => Removed + Expanded + Rescaled + Raised + Reinterpreted + Unligated > 0;
}

/// <summary>
/// Issue #587 (effective computed preview): what a style policy does to a book's own styles, counted over its stylesheets
/// and style attributes exactly as the print rewrites them.
/// </summary>
/// <param name="Raised">The line heights raised to the stated minimum.</param>
/// <param name="NotRaised">The line heights the minimum could not compare, kept as written.</param>
/// <param name="NotFiltered">The shorthands that keep a colour the colour filter takes out.</param>
/// <param name="StyleAttributesLeftOut">The style attributes the print leaves out because it does not keep the book's inline styles.</param>
public sealed record PrintStyleReview( int Raised, int NotRaised, int NotFiltered, int StyleAttributesLeftOut );

/// <summary>
/// What a print profile does to the book's own styles on the way to the page (#450): whether style attributes are kept,
/// which properties are taken out and whether box shorthands are written as longhands first, so that a filter can take
/// out one side or one part. It only ever produces text for the print; the book, its stylesheets and its documents are
/// never changed. A filter looks at property names alone: a declaration it does not name is kept exactly as written,
/// with its comments and spacing, and nothing is loaded, evaluated or run.
/// <list type="bullet">
/// <item>Declarations of at-rules that describe something other than an element, such as <c>@font-face</c> and
/// <c>@page</c>, are descriptors and are never filtered: the page geometry is the profile's, and a font face without
/// its family is no face.</item>
/// <item>A shorthand is filtered by its own name unless shorthands are expanded: <c>border: 1px solid red</c> keeps its
/// colour under the colour filter until <c>expandCss</c> writes it as longhands. Only the box shorthands
/// <see cref="CssShorthands"/> knows are expanded; <c>font</c> and <c>background</c> are not. Issue #587: a shorthand
/// that keeps a colour this way is counted in <see cref="PrintStyleText.NotFiltered"/>, so the inspector can say so.</item>
/// <item>Issue #587 (escaped properties): a property name is matched as a CSS parser reads it, so <c>m\61rgin</c> is the
/// <c>margin</c> the engine applies and the margin filter takes it out.</item>
/// <item>Issue #587 (element/class-specific minimum line height): a stated minimum line height raises every line height of
/// the book's rules and kept style attributes that is below it, as <see cref="PrintLineHeightFloor"/> describes.</item>
/// <item>Issue #417 (input device profile): a stated source device writes the pixel lengths of the book's rules and kept style
/// attributes as CSS pixels of the same physical length, as <see cref="PrintSourcePixels"/> describes.</item>
/// <item>Issue #688: a profile that switches shaping ligatures off takes the ligatures a book asks for by tag out of its
/// feature settings, as <see cref="PrintFontStyle.WithoutLigatureFeatures"/> describes; the other features stay.</item>
/// </list>
/// </summary>
public sealed partial class PrintStylePolicy
{
    /// <summary>The key of the setting that lists further properties to take out.</summary>
    public const string OtherPropertiesKey = "otherCss";

    /// <summary>The key of the toggle that keeps the book's style attributes in the print.</summary>
    public const string KeepInlineKey = "sourceCss";

    /// <summary>The key of the toggle that takes colours out of the book's styles.</summary>
    public const string ColorFilterKey = "filterColors";

    private const string ExpandKey = "expandCss", CustomPropertyPrefix = "--";

    /// <summary>The toggle of each filter.</summary>
    private static readonly ImmutableArray<( string Key, PrintStyleFilters Filter )> FilterKeys =
    [
        ( "filterFonts", PrintStyleFilters.Fonts ), ( "filterMargins", PrintStyleFilters.Margins ), ( "filterPadding", PrintStyleFilters.Padding ),
        ( "filterFloats", PrintStyleFilters.Floats ), ( ColorFilterKey, PrintStyleFilters.Colors )
    ];

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ KeepInlineKey, .. FilterKeys.Select( entry => entry.Key ), OtherPropertiesKey, ExpandKey, PrintSourcePixels.SettingKey ];

    /// <summary>
    /// Issue #587: the settings whose effect on the book's own styles <see cref="Review"/> counts: the minimum line height,
    /// the colour filter and the book's inline styles.
    /// </summary>
    public static ImmutableArray<string> ReviewKeys { get; } = [ PrintLineHeightFloor.SettingKey, ColorFilterKey, KeepInlineKey ];

    private readonly ImmutableHashSet<string> _other;

    /// <param name="keepsInlineStyles">Whether style attributes take part in the print.</param>
    /// <param name="filters">The families of properties taken out of the book's styles.</param>
    /// <param name="otherProperties">Further property names to take out, as a person lists them: separated by commas, semicolons or white space.</param>
    /// <param name="expandsShorthands">Whether shorthand declarations are split into their longhands.</param>
    public PrintStylePolicy( bool keepsInlineStyles, PrintStyleFilters filters, string otherProperties, bool expandsShorthands )
    {
        ArgumentNullException.ThrowIfNull( otherProperties );
        KeepsInlineStyles = keepsInlineStyles;
        Filters = filters;
        ExpandsShorthands = expandsShorthands;
        string[] names = [ .. otherProperties.Split( [ ',', ';', ' ', '\t', '\r', '\n' ], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) ];
        OtherProperties = [ .. names.Where( name => PropertyName().IsMatch( name ) ).Select( Normalized ).Distinct( StringComparer.Ordinal ) ];
        UnusableProperties = [ .. names.Where( name => !PropertyName().IsMatch( name ) ).Distinct( StringComparer.Ordinal ) ];
        _other = [ .. OtherProperties ];
    }

    /// <summary>This policy with the book's absolute font sizes following a base size, or as the book states them for null.</summary>
    public PrintStylePolicy WithFontScale( PrintFontScale? scale ) => With( scale, LineHeightFloor );

    /// <summary>Issue #587: this policy with the book's line heights raised to a minimum, or as the book states them for null.</summary>
    public PrintStylePolicy WithLineHeightFloor( PrintLineHeightFloor? floor ) => With( FontScale, floor );

    private PrintStylePolicy With( PrintFontScale? scale, PrintLineHeightFloor? floor ) =>
        new( KeepsInlineStyles, Filters, string.Join( ",", OtherProperties.Concat( UnusableProperties ) ), ExpandsShorthands )
        {
            FontScale = scale,
            LineHeightFloor = floor,
            SourcePixels = SourcePixels,
            KeepsLigatureFeatures = KeepsLigatureFeatures
        };

    /// <summary>A print that keeps style attributes and changes no style.</summary>
    public static PrintStylePolicy KeepEverything { get; } = new( true, PrintStyleFilters.None, "", false );

    /// <summary>Whether style attributes take part in the print; without them only stylesheets style the text.</summary>
    public bool KeepsInlineStyles { get; }

    public PrintStyleFilters Filters { get; }

    /// <summary>The further properties taken out, in lower case except custom properties, which are case-sensitive.</summary>
    public ImmutableArray<string> OtherProperties { get; }

    /// <summary>What the list of further properties holds that is no property name; it takes no part.</summary>
    public ImmutableArray<string> UnusableProperties { get; }

    /// <summary>Why each entry of <see cref="UnusableProperties"/> takes no part, as the print and the settings inspector report it.</summary>
    public IEnumerable<string> UnusablePropertyMessages => UnusableProperties.Select( name => ErrorText.Format( PrintModelText.PrintStylePropertyNameNotValid, name ) );

    public bool ExpandsShorthands { get; }

    /// <summary>How the book's absolute font sizes follow the profile's base size (#447); null where they stay as the book states them.</summary>
    public PrintFontScale? FontScale { get; private init; }

    /// <summary>Issue #587: the minimum the book's own line heights are raised to; null where they stay as the book states them.</summary>
    public PrintLineHeightFloor? LineHeightFloor { get; private init; }

    /// <summary>Issue #417: how the book's pixel lengths are read; null where they stay CSS pixels.</summary>
    public PrintSourcePixels? SourcePixels { get; private init; }

    /// <summary>Issue #688: whether the ligatures the book asks for by their tags stay in its feature settings.</summary>
    public bool KeepsLigatureFeatures { get; private init; } = true;

    /// <summary>Whether the policy changes any declaration it keeps; without that a stylesheet is used as the book holds it.</summary>
    public bool ChangesDeclarations => Filters != PrintStyleFilters.None || !OtherProperties.IsEmpty || ExpandsShorthands || FontScale is not null || LineHeightFloor is not null
        || SourcePixels is not null || !KeepsLigatureFeatures;

    [ GeneratedRegex( "^(?:--[A-Za-z0-9_-]+|-?[A-Za-z_][A-Za-z0-9_-]*)$" ) ]
    private static partial Regex PropertyName();

    /// <summary>The policy a profile states with its CSS settings.</summary>
    public static PrintStylePolicy Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var filters = FilterKeys.Where( entry => PrintProfiles.Value( profile, entry.Key ).Flag ).Aggregate( PrintStyleFilters.None, ( all, entry ) => all | entry.Filter );
        return new( PrintProfiles.Value( profile, KeepInlineKey ).Flag, filters, PrintProfiles.Value( profile, OtherPropertiesKey ).Text, PrintProfiles.Value( profile, ExpandKey ).Flag )
        {
            LineHeightFloor = PrintLineHeightFloor.Read( profile ),
            SourcePixels = PrintSourcePixels.Read( profile ),
            KeepsLigatureFeatures = PrintFontStyle.KeepsShapingLigatures( profile )
        };
    }

    /// <summary>Whether the policy takes a property out, by its name alone; an escaped name counts as the name a CSS parser reads (#587).</summary>
    public bool Removes( string property )
    {
        ArgumentNullException.ThrowIfNull( property );
        var name = Normalized( CssSource.PropertyName( property ) );
        return _other.Contains( name )
            || ( Filters.HasFlag( PrintStyleFilters.Fonts ) && InFamily( name, "font" ) )
            || ( Filters.HasFlag( PrintStyleFilters.Margins ) && InFamily( name, "margin" ) )
            || ( Filters.HasFlag( PrintStyleFilters.Padding ) && InFamily( name, "padding" ) )
            || ( Filters.HasFlag( PrintStyleFilters.Floats ) && name is "float" or "clear" )
            || ( Filters.HasFlag( PrintStyleFilters.Colors ) && ( name == "color" || name.EndsWith( "-color", StringComparison.Ordinal ) ) );
    }

    /// <summary>
    /// A style attribute as the print uses it: null when style attributes take no part or nothing is left of it,
    /// otherwise its declarations without the filtered ones.
    /// </summary>
    public PrintStyleText? InlineStyle( string style )
    {
        ArgumentNullException.ThrowIfNull( style );
        if ( !KeepsInlineStyles )
            return null;
        var filtered = Filter( style, CssSource.DeclarationList( style ) );
        return filtered.Text.Trim().Length == 0 ? null : filtered;
    }

    /// <summary>A stylesheet as the print uses it: its text without the filtered declarations, everything else as written.</summary>
    public PrintStyleText Stylesheet( string css )
    {
        ArgumentNullException.ThrowIfNull( css );
        return ChangesDeclarations ? Filter( css, CssSource.Stylesheet( css ) ) : new( css, 0, 0, 0 );
    }

    /// <summary>
    /// Issue #587 (effective computed preview; preview and PDF parity): what this policy does to the stylesheets and style
    /// attributes a book's author style read, by the same rewriting the print applies to them.
    /// </summary>
    public PrintStyleReview Review( PrintAuthorStyle author )
    {
        ArgumentNullException.ThrowIfNull( author );
        PrintStyleText[] rewritten = [ .. author.Stylesheets.Select( Stylesheet ), .. author.StyleAttributes.Select( InlineStyle ).OfType<PrintStyleText>() ];
        return new( rewritten.Sum( text => text.Raised ),
            rewritten.Sum( text => text.NotRaised ),
            rewritten.Sum( text => text.NotFiltered ),
            KeepsInlineStyles ? 0 : author.StyleAttributes.Length );
    }

    private static string Normalized( string property ) => property.StartsWith( CustomPropertyPrefix, StringComparison.Ordinal ) ? property : property.ToLowerInvariant();

    private static bool InFamily( string name, string family ) => name == family || name.StartsWith( family + "-", StringComparison.Ordinal );

    /// <summary>Rewrites the declarations the policy changes, last first so the earlier offsets stay true.</summary>
    private PrintStyleText Filter( string text, CssSource source )
    {
        var result = new StringBuilder( text );
        var counts = new FilterCounts();
        foreach ( var declaration in source.Declarations.Where( declaration => !declaration.Descriptor ).Reverse() )
        {
            counts.Declaration = declaration.Start;
            if ( Removes( declaration.Property ) )
            {
                counts.Removed ++;
                result.Remove( declaration.Start, declaration.End - declaration.Start );
                continue;
            }

            var name = Normalized( CssSource.PropertyName( declaration.Property ) );
            var ( stated, important ) = SourceModel.InlineStyle.SplitImportance( text[ declaration.ValueStart .. declaration.ValueEnd ] );
            var value = Reinterpreted( name, stated, counts );
            if ( Rewritten( name, value, counts ) is ( true, var replacement ) )
            {
                if ( ( replacement ?? ( value == stated ? null : value ) ) is { } written )
                {
                    ReplaceValue( result, text, declaration, written + Importance( important ) );
                }

                continue;
            }

            if ( LineHeightFloor is not null && name == CssProperties.Font && value.Contains( '/' ) )
            {
                counts.CountNotRaised();
            }

            if ( Filters.HasFlag( PrintStyleFilters.Colors ) && CssShorthands.HoldsColor( name ) && !( ExpandsShorthands && CssShorthands.IsKnown( name ) ) )
            {
                counts.CountNotFiltered();
            }

            if ( !ExpandsShorthands || !CssShorthands.IsKnown( name ) || CssShorthands.Expand( name, value ) is not { } longhands )
            {
                counts.NotExpanded += ExpandsShorthands && CssShorthands.IsKnown( name ) ? 1 : 0;
                if ( value != stated )
                {
                    ReplaceValue( result, text, declaration, value + Importance( important ) );
                }

                continue;
            }

            counts.Expanded ++;
            var kept = longhands.Where( longhand => !Removes( longhand.Property ) ).ToArray();
            counts.Removed += longhands.Length - kept.Length;
            var terminated = declaration.End > declaration.ValueEnd;
            var longhandText = string.Join( "; ", kept.Select( longhand => longhand.Property + ": " + longhand.Value + Importance( important ) ) );
            result.Remove( declaration.Start, declaration.End - declaration.Start ).Insert( declaration.Start, longhandText.Length > 0 && terminated ? longhandText + ";" : longhandText );
        }

        return new( result.ToString(), counts.Removed, counts.Expanded, counts.NotExpanded )
        {
            Rescaled = counts.Rescaled,
            Raised = counts.Raised,
            NotRaised = counts.NotRaisedAt.Count,
            NotFiltered = counts.NotFilteredAt.Count,
            NotRaisedAt = [ .. counts.NotRaisedAt.Order() ],
            NotFilteredAt = [ .. counts.NotFilteredAt.Order() ],
            Reinterpreted = counts.Reinterpreted,
            Unligated = counts.Unligated
        };
    }

    /// <summary>
    /// Issue #417: a declared value with its pixel lengths read as the source device's pixels, or the value as stated where
    /// no device is stated or the size follows the base size (#447), whose proportion to the body text decides it.
    /// </summary>
    private string Reinterpreted( string name, string value, FilterCounts counts )
    {
        if ( SourcePixels is null || ( FontScale is not null && name is CssProperties.FontSize or CssProperties.Font ) )
            return value;
        var reinterpreted = SourcePixels.Reinterpret( value );
        counts.Reinterpreted += reinterpreted == value ? 0 : 1;
        return reinterpreted;
    }

    /// <summary>
    /// Whether a value-rewriting policy owns the declaration, and the value it writes instead, if any: a font size that
    /// follows the base size (#447), a line height raised to the minimum (#587), feature settings without ligatures (#688).
    /// An owned declaration is not expanded.
    /// </summary>
    private ( bool Handled, string? Replacement ) Rewritten( string name, string value, FilterCounts counts )
    {
        if ( !KeepsLigatureFeatures && PrintFontStyle.WithoutLigatureFeatures( name, value ) is { } features )
        {
            counts.Unligated ++;
            return ( true, features );
        }

        if ( FontScale is not null && name == CssProperties.FontSize )
        {
            var size = FontScale.Rescale( value );
            counts.Rescaled += size is null ? 0 : 1;
            return ( true, size );
        }

        // Issue #592 (font-size mapping of the shorthand): the size in a font shorthand follows the base size as well.
        if ( name == CssProperties.Font && FontScale?.RescaleShorthand( value ) is { } shorthand )
        {
            counts.Rescaled ++;
            if ( LineHeightFloor is not null && value.Contains( '/' ) )
            {
                counts.CountNotRaised();
            }

            return ( true, shorthand );
        }

        if ( LineHeightFloor is null || name != CssProperties.LineHeight )
            return ( false, null );
        var ( comparison, raised ) = LineHeightFloor.Compare( value );
        switch ( comparison )
        {
            case PrintLineHeightComparison.Raised:
                counts.Raised ++;
                return ( true, raised );
            case PrintLineHeightComparison.NotCompared:
                counts.CountNotRaised();
                break;
            case PrintLineHeightComparison.Kept:
            default:
                break;
        }

        return ( true, null );
    }

    /// <summary>Writes a declaration's new value in place of the old one, with the white space around the old value kept.</summary>
    private static void ReplaceValue( StringBuilder result, string text, CssSourceDeclaration declaration, string replacement )
    {
        var written = text[ declaration.ValueStart .. declaration.ValueEnd ];
        var before = written[ .. ^ written.TrimStart().Length ];
        var after = written[ written.TrimEnd().Length .. ];
        result.Remove( declaration.ValueStart, written.Length ).Insert( declaration.ValueStart, before + replacement + after );
    }

    /// <summary>What one filtering pass counted; it owns the running totals so the rewriting steps can add to them.</summary>
    private sealed class FilterCounts
    {
        public int Removed { get; set; }
        public int Expanded { get; set; }
        public int NotExpanded { get; set; }
        public int Rescaled { get; set; }
        public int Raised { get; set; }
        public int Reinterpreted { get; set; }
        public int Unligated { get; set; }

        /// <summary>The offset of the declaration being rewritten, where what it cannot do is recorded.</summary>
        public int Declaration { get; set; }

        public List<int> NotRaisedAt { get; } = [];
        public List<int> NotFilteredAt { get; } = [];

        public void CountNotRaised() => NotRaisedAt.Add( Declaration );

        public void CountNotFiltered() => NotFilteredAt.Add( Declaration );
    }

    private static string Importance( bool important ) => important ? " " + SourceModel.InlineStyle.ImportantMark : "";
}
