using System.Collections.Frozen;
using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// Writes the box shorthands whose longhands follow from their value alone as those longhands: the four-sided
/// <c>margin</c>, <c>padding</c>, <c>border-width</c>, <c>border-style</c> and <c>border-color</c>, and the
/// width-style-color shorthands <c>border</c>, <c>border-top</c>, <c>border-right</c>, <c>border-bottom</c>,
/// <c>border-left</c> and <c>outline</c>. A part a shorthand leaves out is written with its initial value, as the
/// shorthand resets it. Every other shorthand, and a value this reader cannot split with certainty, such as one with
/// <c>var()</c>, is not expanded.
/// </summary>
internal static class CssShorthands
{
    private const string Top = "top", Right = "right", Bottom = "bottom", Left = "left", Width = "width", Style = "style", Color = "color", Border = "border", Outline = "outline";
    private const string InitialWidth = "medium", InitialStyle = "none", InitialColor = "currentcolor";

    private static readonly ImmutableArray<string> Sides = [ Top, Right, Bottom, Left ];

    /// <summary>The four-sided shorthands with the pattern of their longhands, where the side takes the place of the mark.</summary>
    private static readonly FrozenDictionary<string, string> FourSided = new Dictionary<string, string>( StringComparer.Ordinal )
    {
        [ "margin" ] = "margin-{0}",
        [ "padding" ] = "padding-{0}",
        [ "border-width" ] = "border-{0}-width",
        [ "border-style" ] = "border-{0}-style",
        [ "border-color" ] = "border-{0}-color"
    }.ToFrozenDictionary( StringComparer.Ordinal );

    /// <summary>The width-style-color shorthands with the prefixes of the longhands each sets.</summary>
    private static readonly FrozenDictionary<string, ImmutableArray<string>> Lines = new Dictionary<string, ImmutableArray<string>>( StringComparer.Ordinal )
    {
        [ Border ] = [ .. Sides.Select( side => Border + "-" + side ) ],
        [ Border + "-" + Top ] = [ Border + "-" + Top ],
        [ Border + "-" + Right ] = [ Border + "-" + Right ],
        [ Border + "-" + Bottom ] = [ Border + "-" + Bottom ],
        [ Border + "-" + Left ] = [ Border + "-" + Left ],
        [ Outline ] = [ Outline ]
    }.ToFrozenDictionary( StringComparer.Ordinal );

    private static readonly FrozenSet<string> LineStyles = FrozenSet.Create( StringComparer.Ordinal,
        "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset", "auto" );

    private static readonly FrozenSet<string> LineWidths = FrozenSet.Create( StringComparer.Ordinal, "thin", "medium", "thick" );

    private static readonly FrozenSet<string> GlobalValues = FrozenSet.Create( StringComparer.Ordinal, "inherit", "initial", "unset", "revert", "revert-layer" );

    /// <summary>Whether a property is one of the shorthands this reader knows, whatever its value.</summary>
    internal static bool IsKnown( string property ) => property.ToLowerInvariant() is var name && ( FourSided.ContainsKey( name ) || Lines.ContainsKey( name ) );

    /// <summary>
    /// Issue #587 (unsupported shorthand): the shorthands that may set a colour among their parts. Only the box shorthands of
    /// <see cref="Lines"/> can be written as longhands; the others keep their colour under the colour filter.
    /// </summary>
    private static readonly FrozenSet<string> ColorShorthands = FrozenSet.Create( StringComparer.Ordinal,
        [ .. Lines.Keys, "background", "text-decoration", "column-rule", "text-emphasis", "border-block", "border-inline", "border-block-start", "border-block-end", "border-inline-start", "border-inline-end" ] );

    /// <summary>Whether a property, in lower case, is a shorthand that may set a colour among its parts.</summary>
    internal static bool HoldsColor( string property ) => ColorShorthands.Contains( property );

    /// <summary>
    /// The longhands a shorthand declaration sets, in the order CSS lists them, or null when the property is not a
    /// known shorthand or its value cannot be split with certainty.
    /// </summary>
    /// <param name="property">The shorthand property name, in any letter case.</param>
    /// <param name="value">The value without an importance mark.</param>
    internal static ImmutableArray<( string Property, string Value )>? Expand( string property, string value )
    {
        var name = property.ToLowerInvariant();
        if ( value.Contains( "var(", StringComparison.OrdinalIgnoreCase ) || value.Contains( '\\' ) || !InlineStyle.IsBalanced( value ) )
            return null;
        string[] parts = [ .. InlineStyle.SplitTopLevel( value.Replace( '\t', ' ' ).Replace( '\n', ' ' ).Replace( '\r', ' ' ), ' ' ) ];
        if ( parts.Length == 0 || parts.Any( part => part.Contains( "/*", StringComparison.Ordinal ) ) )
            return null;
        if ( FourSided.TryGetValue( name, out var pattern ) )
            return parts.Length > Sides.Length ? null : [ .. Sides.Select( ( side, index ) => ( string.Format( CultureInfo.InvariantCulture, pattern, side ), SideValue( parts, index ) ) ) ];
        return Lines.TryGetValue( name, out var prefixes ) && Line( parts ) is { } line
            ? [ .. prefixes.SelectMany( prefix => ( IEnumerable<( string, string )> ) [ ( prefix + "-" + Width, line.Width ), ( prefix + "-" + Style, line.Style ), ( prefix + "-" + Color, line.Color ) ] ) ]
            : null;
    }

    /// <summary>The value of one side of a four-sided shorthand: one value is every side, two are vertical and horizontal, three leave the left like the right.</summary>
    private static string SideValue( string[] parts, int side ) => parts.Length switch
    {
        1 => parts[ 0 ],
        2 => parts[ side % 2 ],
        3 => parts[ side == 3 ? 1 : side ],
        _ => parts[ side ]
    };

    /// <summary>The width, style and color of a line shorthand, each stated at most once and in any order; null when a part is stated twice.</summary>
    private static ( string Width, string Style, string Color )? Line( string[] parts )
    {
        if ( parts is [ var only ] && GlobalValues.Contains( only.ToLowerInvariant() ) )
            return ( only, only, only );
        string? width = null, style = null, color = null;
        foreach ( var part in parts )
        {
            var lower = part.ToLowerInvariant();
            if ( GlobalValues.Contains( lower ) )
                return null;
            ref var slot = ref color;
            if ( LineStyles.Contains( lower ) )
            {
                slot = ref style;
            }
            else if ( LineWidths.Contains( lower ) || char.IsAsciiDigit( lower[ 0 ] ) || lower[ 0 ] is '.' or '+' or '-' || lower.StartsWith( "calc(", StringComparison.Ordinal ) )
            {
                slot = ref width;
            }

            if ( slot is not null )
                return null;
            slot = part;
        }

        return ( width ?? InitialWidth, style ?? InitialStyle, color ?? InitialColor );
    }
}
