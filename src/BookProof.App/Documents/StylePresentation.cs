using System.Globalization;
using System.Text.RegularExpressions;

namespace BookProof.App.Documents;

internal static class StylePresentation
{
    internal static double Length( string? css, double basis )
    {
        if ( css is null )
            return basis;
        var match = Regex.Match( css, @"^(-?(?:\d+(?:\.\d+)?|\.\d+))(em|rem|pt|px|%)?$" );
        if ( !match.Success || !double.TryParse( match.Groups[ 1 ].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value ) )
            return basis;
        return Math.Clamp( value * ( match.Groups[ 2 ].Value switch
        {
            "em" => basis,
            "rem" => 16,
            "pt" => 96d / 72,
            "%" => basis / 100,
            _ => 1
        } ),
            0,
            1000 );
    }

    internal static double LineHeight( string? css, double fontSize ) => css is null || css == "normal" ? fontSize * 1.5 : double.TryParse( css, NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier ) ? Math.Clamp( multiplier * fontSize, 1, 1000 ) : Math.Max( 1, Length( css, fontSize ) );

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
}
