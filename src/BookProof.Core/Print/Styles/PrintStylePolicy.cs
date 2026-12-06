using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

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

    public bool Changed => Removed + Expanded + Rescaled > 0;
}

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
/// <see cref="CssShorthands"/> knows are expanded; <c>font</c> and <c>background</c> are not.</item>
/// </list>
/// </summary>
public sealed partial class PrintStylePolicy
{
    /// <summary>The key of the setting that lists further properties to take out.</summary>
    public const string OtherPropertiesKey = "otherCss";

    private const string KeepInlineKey = "sourceCss", ExpandKey = "expandCss", CustomPropertyPrefix = "--";

    /// <summary>The toggle of each filter.</summary>
    private static readonly ImmutableArray<( string Key, PrintStyleFilters Filter )> FilterKeys =
    [
        ( "filterFonts", PrintStyleFilters.Fonts ), ( "filterMargins", PrintStyleFilters.Margins ), ( "filterPadding", PrintStyleFilters.Padding ),
        ( "filterFloats", PrintStyleFilters.Floats ), ( "filterColors", PrintStyleFilters.Colors )
    ];

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ KeepInlineKey, .. FilterKeys.Select( entry => entry.Key ), OtherPropertiesKey, ExpandKey ];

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

    /// <summary>A print that keeps style attributes and changes no style.</summary>
    /// <summary>This policy with the book's absolute font sizes following a base size, or as the book states them for null.</summary>
    public PrintStylePolicy WithFontScale( PrintFontScale? scale ) => new( KeepsInlineStyles, Filters, string.Join( ",", OtherProperties.Concat( UnusableProperties ) ), ExpandsShorthands )
    {
        FontScale = scale
    };

    public static PrintStylePolicy KeepEverything { get; } = new( true, PrintStyleFilters.None, "", false );

    /// <summary>Whether style attributes take part in the print; without them only stylesheets style the text.</summary>
    public bool KeepsInlineStyles { get; }

    public PrintStyleFilters Filters { get; }

    /// <summary>The further properties taken out, in lower case except custom properties, which are case-sensitive.</summary>
    public ImmutableArray<string> OtherProperties { get; }

    /// <summary>What the list of further properties holds that is no property name; it takes no part.</summary>
    public ImmutableArray<string> UnusableProperties { get; }

    /// <summary>Why each entry of <see cref="UnusableProperties"/> takes no part, as the print and the settings inspector report it.</summary>
    public IEnumerable<string> UnusablePropertyMessages => UnusableProperties.Select( name => ErrorText.Format( ErrorText.PrintStylePropertyNameNotValid, name ) );

    public bool ExpandsShorthands { get; }

    /// <summary>Whether the policy changes any declaration it keeps; without that a stylesheet is used as the book holds it.</summary>
    /// <summary>How the book's absolute font sizes follow the profile's base size (#447); null where they stay as the book states them.</summary>
    public PrintFontScale? FontScale { get; init; }

    public bool ChangesDeclarations => Filters != PrintStyleFilters.None || !OtherProperties.IsEmpty || ExpandsShorthands || FontScale is not null;

    [ GeneratedRegex( "^(?:--[A-Za-z0-9_-]+|-?[A-Za-z_][A-Za-z0-9_-]*)$" ) ]
    private static partial Regex PropertyName();

    /// <summary>The policy a profile states with its CSS settings.</summary>
    public static PrintStylePolicy Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var filters = FilterKeys.Where( entry => PrintProfiles.Value( profile, entry.Key ).Flag ).Aggregate( PrintStyleFilters.None, ( all, entry ) => all | entry.Filter );
        return new( PrintProfiles.Value( profile, KeepInlineKey ).Flag, filters, PrintProfiles.Value( profile, OtherPropertiesKey ).Text, PrintProfiles.Value( profile, ExpandKey ).Flag );
    }

    /// <summary>Whether the policy takes a property out, by its name alone.</summary>
    public bool Removes( string property )
    {
        ArgumentNullException.ThrowIfNull( property );
        var name = Normalized( property.Trim() );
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

    private static string Normalized( string property ) => property.StartsWith( CustomPropertyPrefix, StringComparison.Ordinal ) ? property : property.ToLowerInvariant();

    private static bool InFamily( string name, string family ) => name == family || name.StartsWith( family + "-", StringComparison.Ordinal );

    /// <summary>Rewrites the declarations the policy changes, last first so the earlier offsets stay true.</summary>
    private PrintStyleText Filter( string text, CssSource source )
    {
        var result = new StringBuilder( text );
        int removed = 0, expanded = 0, notExpanded = 0, rescaled = 0;
        foreach ( var declaration in source.Declarations.Where( declaration => !declaration.Descriptor ).Reverse() )
        {
            if ( Removes( declaration.Property ) )
            {
                removed ++;
                result.Remove( declaration.Start, declaration.End - declaration.Start );
                continue;
            }

            var ( value, important ) = Core.InlineStyle.SplitImportance( text[ declaration.ValueStart .. declaration.ValueEnd ] );
            if ( FontScale is not null && Normalized( declaration.Property ) == CssProperties.FontSize )
            {
                if ( FontScale.Rescale( value ) is { } size )
                {
                    rescaled ++;
                    var written = text[ declaration.ValueStart .. declaration.ValueEnd ];
                    var before = written[ .. ( written.Length - written.TrimStart().Length ) ];
                    var after = written[ written.TrimEnd().Length .. ];
                    result.Remove( declaration.ValueStart, written.Length ).Insert( declaration.ValueStart, before + size + Importance( important ) + after );
                }

                continue;
            }

            if ( !ExpandsShorthands || !CssShorthands.IsKnown( declaration.Property ) )
                continue;
            if ( CssShorthands.Expand( declaration.Property, value ) is not { } longhands )
            {
                notExpanded ++;
                continue;
            }

            expanded ++;
            var kept = longhands.Where( longhand => !Removes( longhand.Property ) ).ToArray();
            removed += longhands.Length - kept.Length;
            var terminated = declaration.End > declaration.ValueEnd;
            var longhandText = string.Join( "; ", kept.Select( longhand => longhand.Property + ": " + longhand.Value + Importance( important ) ) );
            result.Remove( declaration.Start, declaration.End - declaration.Start ).Insert( declaration.Start, longhandText.Length > 0 && terminated ? longhandText + ";" : longhandText );
        }

        return new( result.ToString(), removed, expanded, notExpanded )
        {
            Rescaled = rescaled
        };
    }

    private static string Importance( bool important ) => important ? " " + Core.InlineStyle.ImportantMark : "";
}
