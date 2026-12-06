using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.App.Documents;

internal static partial class StylePresentation
{
    internal const double DefaultFontSize = 16;
    private const double CssPixelsPerInch = 96;
    private const double PointsPerInch = 72;
    private const double MaximumPixels = 1000;
    private const double DefaultLineHeight = 1.5;

    /// <summary>The computed CSS color form, rgb( r, g, b ) or rgba( r, g, b, a ).</summary>
    [ GeneratedRegex( @"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*(?:,\s*(\d*\.?\d+)\s*)?\)$" ) ]
    private static partial Regex CssRgb();

    [ GeneratedRegex( @"^(-?(?:\d+(?:\.\d+)?|\.\d+))(em|rem|pt|px|%)?$" ) ]
    private static partial Regex CssLength();

    internal static FontWeight Weight( string? css ) => css is "bold" or "600" or "700" or "800" or "900" ? FontWeight.Bold : FontWeight.Normal;

    internal static FontStyle Slant( string? css ) => css is "italic" or "oblique" ? FontStyle.Italic : FontStyle.Normal;

    internal static double Length( string? css, double basis )
    {
        if ( css is null )
            return basis;
        var match = CssLength().Match( css );
        if ( !match.Success || !double.TryParse( match.Groups[ 1 ].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value ) )
            return basis;
        return Math.Clamp( value * ( match.Groups[ 2 ].Value switch
        {
            "em" => basis,
            "rem" => DefaultFontSize,
            "pt" => CssPixelsPerInch / PointsPerInch,
            "%" => basis / 100,
            _ => 1
        } ),
            0,
            MaximumPixels );
    }

    internal static double LineHeight( string? css, double fontSize ) => css is null || css == "normal" ? fontSize * DefaultLineHeight : double.TryParse( css, NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier ) ? Math.Clamp( multiplier * fontSize, 1, MaximumPixels ) : Math.Max( 1, Length( css, fontSize ) );

    internal static IBrush? Brush( string? value )
    {
        if ( value is { Length: 9 } && value[ 0 ] == '#' && uint.TryParse( value.AsSpan( 1 ), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgba ) )
            return new SolidColorBrush( Color.FromArgb( ( byte ) rgba, ( byte ) ( rgba >> 24 ), ( byte ) ( rgba >> 16 ), ( byte ) ( rgba >> 8 ) ) );
        return value is not null && Color.TryParse( value, out var color ) ? new SolidColorBrush( color ) : null;
    }

    /// <summary>A brush for a computed color, which AngleSharp writes as rgb() or rgba(); a fully transparent color paints nothing.</summary>
    internal static IBrush? ComputedBrush( string? value ) => value is not null && CssRgb().Match( value ) is { Success: true } rgb ? RgbBrush( rgb ) : Brush( value );

    /// <summary>A brush for a computed rgb() or rgba() color; a fully transparent color paints nothing.</summary>
    private static IBrush? RgbBrush( Match rgb )
    {
        var alpha = rgb.Groups[ 4 ].Success ? double.Parse( rgb.Groups[ 4 ].Value, CultureInfo.InvariantCulture ) : 1;
        return alpha <= 0 ? null : new SolidColorBrush( Color.FromArgb( ( byte ) Math.Round( Math.Clamp( alpha, 0, 1 ) * byte.MaxValue ), Channel( 1 ), Channel( 2 ), Channel( 3 ) ) );
        byte Channel( int group ) => ( byte ) Math.Clamp( int.Parse( rgb.Groups[ group ].Value, CultureInfo.InvariantCulture ), 0, byte.MaxValue );
    }

    internal static TextAlignment Alignment( string? css ) => css switch
    {
        "center" => TextAlignment.Center,
        "right" or "end" => TextAlignment.Right,
        "justify" => TextAlignment.Justify,
        _ => TextAlignment.Left
    };

    internal static FontFamily Font( string? css, IReadOnlyDictionary<string, FontFamily>? bookFaces = null ) => FontCatalog.Resolve( css, bookFaces );

    internal static TextDecorationCollection? Decorations( string? css ) => css switch
    {
        "underline" => TextDecorations.Underline,
        "line-through" => TextDecorations.Strikethrough,
        "underline line-through" => new TextDecorationCollection( TextDecorations.Underline.Concat( TextDecorations.Strikethrough ) ),
        _ => null
    };

    /// <summary>Merges the collections in order, keeping the first decoration at each location.</summary>
    internal static TextDecorationCollection? MergeDecorations( TextDecorationCollection? first, TextDecorationCollection? second, TextDecorationCollection? third = null )
    {
        var merged = MergePair( first, second );
        return third is null ? merged : MergePair( merged, third );
    }

    /// <summary>Returns a collection as it is when the other adds nothing; otherwise a new one with the first decoration at each location.</summary>
    private static TextDecorationCollection? MergePair( TextDecorationCollection? first, TextDecorationCollection? second )
    {
        if ( first is not { Count: > 0 } )
            return second;
        if ( second is not { Count: > 0 } || ReferenceEquals( first, second ) )
            return first;
        var decorations = first.Concat( second )
            .DistinctBy( decoration => decoration.Location )
            .ToArray();
        return new TextDecorationCollection( decorations );
    }
}
