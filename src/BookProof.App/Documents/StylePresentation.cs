using System.Globalization;
using System.Text.RegularExpressions;

namespace BookProof.App.Documents;

internal static partial class StylePresentation
{
    internal const double DefaultFontSize = 16;
    private const double CssPixelsPerInch = 96;
    private const double PointsPerInch = 72;
    private const double MaximumPixels = 1000;
    private const double DefaultLineHeight = 1.5;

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

    internal static TextAlignment Alignment( string? css ) => css switch
    {
        "center" => TextAlignment.Center,
        "right" or "end" => TextAlignment.Right,
        "justify" => TextAlignment.Justify,
        _ => TextAlignment.Left
    };

    internal static FontFamily Font( string? css ) => css?.Contains( "sans", StringComparison.OrdinalIgnoreCase ) == true ? FontFamily.Default : css?.Contains( "mono", StringComparison.OrdinalIgnoreCase ) == true ? StudioControls.Mono : StudioControls.Serif;

    internal static TextDecorationCollection? Decorations( string? css ) => css switch
    {
        "underline" => TextDecorations.Underline,
        "line-through" => TextDecorations.Strikethrough,
        "underline line-through" => new TextDecorationCollection( TextDecorations.Underline.Concat( TextDecorations.Strikethrough ) ),
        _ => null
    };

    internal static TextDecorationCollection? MergeDecorations( TextDecorationCollection? first, TextDecorationCollection? second, TextDecorationCollection? third = null )
    {
        if ( first is not { Count: > 0 } )
            return third is null ? second : MergeDecorations( second, third );
        if ( second is not { Count: > 0 } || ReferenceEquals( first, second ) )
            return third is null ? first : MergeDecorations( first, third );
        var decorations = first.Concat( second )
            .DistinctBy( decoration => decoration.Location )
            .ToArray();
        var merged = new TextDecorationCollection( decorations );
        return third is null ? merged : MergeDecorations( merged, third );
    }
}
