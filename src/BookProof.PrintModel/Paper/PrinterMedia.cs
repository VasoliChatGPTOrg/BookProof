using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>A media size a printer reports, in whole micrometers, portrait like the paper catalog.</summary>
public readonly record struct PrinterMediaSize( long WidthMicrometers, long HeightMicrometers )
{
    public static PrinterMediaSize Of( long widthMicrometers, long heightMicrometers ) =>
        new( Math.Min( widthMicrometers, heightMicrometers ), Math.Max( widthMicrometers, heightMicrometers ) );

    /// <summary>How far the edges of two sizes lie apart: the larger of the two differences.</summary>
    public long DistanceTo( PrinterMediaSize other ) =>
        Math.Max( Math.Abs( WidthMicrometers - other.WidthMicrometers ), Math.Abs( HeightMicrometers - other.HeightMicrometers ) );
}

/// <summary>
/// The sizes of the media a printer reports (#415). It names its media with PWG 5101.1 self-describing names such as
/// <c>iso_a4_210x297mm</c> or <c>na_letter_8.5x11in</c>.
/// </summary>
public static partial class PrinterMedia
{
    /// <summary>The size a PWG 5101.1 media name states in millimeters or inches, or null for a name that states none.</summary>
    public static PrinterMediaSize? Parse( string mediaName )
    {
        var match = SelfDescribingSize().Match( mediaName.Trim() );
        if ( !match.Success )
            return null;

        var unit = match.Groups[ "unit" ].Value == "in" ? PaperUnit.Inch : PaperUnit.Millimeter;
        return PrinterMediaSize.Of( Edge( match.Groups[ "width" ].Value, unit ), Edge( match.Groups[ "height" ].Value, unit ) );

        static long Edge( string text, PaperUnit unit ) => PaperUnits.ToMicrometers( decimal.Parse( text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture ), unit );
    }

    [ GeneratedRegex( @"_(?<width>\d+(?:\.\d+)?)x(?<height>\d+(?:\.\d+)?)(?<unit>mm|in)$", RegexOptions.CultureInvariant ) ]
    private static partial Regex SelfDescribingSize();
}
