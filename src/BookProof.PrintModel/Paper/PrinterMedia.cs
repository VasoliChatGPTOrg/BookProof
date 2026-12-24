using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>A media size a printer reports, in whole micrometers, portrait like the paper catalog.</summary>
public readonly record struct PrinterMediaSize( long WidthMicrometers, long HeightMicrometers )
{
    public static PrinterMediaSize Of( long widthMicrometers, long heightMicrometers ) =>
        new( Math.Min( widthMicrometers, heightMicrometers ), Math.Max( widthMicrometers, heightMicrometers ) );
}

/// <summary>
/// The media a printer reports, matched to the paper catalog (#415). A printer names its media with PWG 5101.1
/// self-describing names such as <c>iso_a4_210x297mm</c> or <c>na_letter_8.5x11in</c>, or states IPP media sizes in
/// hundredths of a millimeter. Matching only narrows what a picker lists when a person asks for it: a PDF can still use any
/// catalog or custom size, and no installed printer is needed to choose one.
/// </summary>
public static partial class PrinterMedia
{
    /// <summary>
    /// How far a reported edge may lie from a catalog edge and still be the same size: IPP states sizes in hundredths of a
    /// millimeter, which puts an inch size up to 5 µm off. The two closest distinct catalog sizes lie further apart.
    /// </summary>
    private const long SizeToleranceMicrometers = 5;

    private const int MicrometersPerHundredthMillimeter = 10;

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

    /// <summary>An IPP <c>media-size</c>, whose x and y dimensions are hundredths of a millimeter.</summary>
    public static PrinterMediaSize FromIpp( int xDimension, int yDimension ) =>
        PrinterMediaSize.Of( ( long ) xDimension * MicrometersPerHundredthMillimeter, ( long ) yDimension * MicrometersPerHundredthMillimeter );

    /// <summary>Whether a sheet of the media has the size of the format, in either orientation.</summary>
    public static bool Matches( PaperFormat format, PrinterMediaSize media ) => SameSize( PrinterMediaSize.Of( format.WidthMicrometers, format.HeightMicrometers ), media );

    /// <summary>Whether two sizes are of the same paper, stated in units that round differently.</summary>
    public static bool SameSize( PrinterMediaSize one, PrinterMediaSize other, long toleranceMicrometers = SizeToleranceMicrometers ) =>
        Math.Abs( one.WidthMicrometers - other.WidthMicrometers ) <= toleranceMicrometers
        && Math.Abs( one.HeightMicrometers - other.HeightMicrometers ) <= toleranceMicrometers;

    /// <summary>The formats, in their order, that one of the printer's media has the size of.</summary>
    public static ImmutableArray<PaperFormat> Supported( IEnumerable<PaperFormat> formats, IReadOnlyCollection<PrinterMediaSize> media ) =>
        [ .. formats.Where( format => media.Any( size => Matches( format, size ) ) ) ];

    [ GeneratedRegex( @"_(?<width>\d+(?:\.\d+)?)x(?<height>\d+(?:\.\d+)?)(?<unit>mm|in)$", RegexOptions.CultureInvariant ) ]
    private static partial Regex SelfDescribingSize();
}
