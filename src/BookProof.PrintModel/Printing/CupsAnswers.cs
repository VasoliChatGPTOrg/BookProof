using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>What the command-line programs of CUPS answer and are asked (#418), apart from running them.</summary>
public static partial class CupsAnswers
{
    private const string PageSizeOption = "PageSize", MediaOption = "media", DuplexOption = "Duplex", CustomSize = "Custom.";

    /// <summary>A driver writes a size without a name of its own in points, 72 to the inch.</summary>
    private const long MicrometersPerInch = PaperUnits.MicrometersPerInch, PointsPerInch = 72;

    /// <summary>
    /// The printers <c>lpstat -e</c> lists, one name a line, with the default one of <c>lpstat -d</c> first. That one is named after the last colon of
    /// a sentence in the language of the system; a system without a default printer says so in a sentence without a colon.
    /// </summary>
    public static ImmutableArray<Printer> Printers( string names, string standard )
    {
        var chosen = standard.LastIndexOfAny( [ ':', '\uFF1A' ] ) is >= 0 and var colon ? standard[ ( colon + 1 ) .. ].Trim() : null;
        return
        [
            .. names.Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries )
                .Select( name => new Printer( name, name.Replace( '_', ' ' ), name == chosen ) )
                .OrderByDescending( printer => printer.IsDefault )
        ];
    }

    /// <summary>
    /// What <c>lpoptions -l</c> says of a printer: a line for each option with its keyword, its name after a slash, and its choices after a colon,
    /// the one in force with an asterisk.
    /// </summary>
    public static PrinterCapabilities Capabilities( string options )
    {
        ImmutableArray<PrinterPaper> papers = [];
        bool any = false, both = false;

        foreach ( var line in options.Split( '\n' ) )
        {
            if ( line.IndexOf( ':', StringComparison.Ordinal ) is not ( > 0 and var colon ) )
                continue;

            var keyword = line[ .. colon ].Split( '/' )[ 0 ].Trim();
            var choices = line[ ( colon + 1 ) .. ].Split( ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
            if ( keyword is PageSizeOption or MediaOption )
            {
                any = choices.Any( choice => choice.TrimStart( '*' ).StartsWith( CustomSize, StringComparison.Ordinal ) );
                papers = [ .. choices.Select( Paper ).OfType<PrinterPaper>() ];
            }
            else if ( keyword.EndsWith( DuplexOption, StringComparison.Ordinal ) )
            {
                both = choices.Any( choice => choice.Contains( "Tumble", StringComparison.OrdinalIgnoreCase ) );
            }
        }

        return new( papers, any || papers.IsEmpty, both );
    }

    /// <summary>The arguments of <c>lp</c> for a job whose PDF comes on its standard input.</summary>
    public static ImmutableArray<string> Arguments( PrintJob job )
    {
        List<string> arguments = [ "-n", job.Copies.ToString( CultureInfo.InvariantCulture ), "-t", job.Title ];
        if ( job.Printer is { } printer )
        {
            arguments.InsertRange( 0, [ "-d", printer.Id ] );
        }

        Option( "collate", "true" );
        Option( "sides", job.Sides switch
        {
            PrinterSides.LongEdge => "two-sided-long-edge",
            PrinterSides.ShortEdge => "two-sided-short-edge",
            _ => "one-sided"
        } );
        if ( job.Paper is { } paper )
        {
            Option( MediaOption, paper.Id.Length > 0 ? paper.Id : Stated( paper.Size ) );
        }

        // Without it a queue shrinks a page as large as the paper to the part it can reach.
        Option( "print-scaling", job.FitsPaper ? "fit" : "none" );
        return [ .. arguments ];

        void Option( string name, string value ) => arguments.AddRange( [ "-o", name + "=" + value ] );

        static string Stated( PrinterMediaSize size ) =>
            string.Create( CultureInfo.InvariantCulture, $"{CustomSize}{Millimeters( size.WidthMicrometers )}x{Millimeters( size.HeightMicrometers )}mm" );

        static decimal Millimeters( long micrometers ) => PaperUnits.FromMicrometers( micrometers, PaperUnit.Millimeter );
    }

    /// <summary>A paper as a driver names it: after the catalog, such as <c>A4</c>, in points, such as <c>w612h1008</c>, or as PWG 5101.1 does.</summary>
    private static PrinterPaper? Paper( string choice )
    {
        var id = choice.TrimStart( '*' );
        if ( id.StartsWith( CustomSize, StringComparison.Ordinal ) )
            return null;

        // A4.Borderless is the same sheet, printed to its edges.
        var name = id.Split( '.' )[ 0 ];
        var size = PrinterMedia.Parse( id );
        if ( size is null && PaperCatalog.Find( name.StartsWith( "Env", StringComparison.Ordinal ) ? name[ 3 .. ] : name ) is { } format )
        {
            size = PrinterMediaSize.Of( format.WidthMicrometers, format.HeightMicrometers );
        }

        if ( size is null && SizeInPoints().Match( name ) is { Success: true } points )
        {
            size = PrinterMediaSize.Of( Edge( points.Groups[ "width" ] ), Edge( points.Groups[ "height" ] ) );
        }

        return size is { } known ? new( id, known, choice.StartsWith( '*' ) ) : null;

        static long Edge( Group points ) => long.Parse( points.Value, CultureInfo.InvariantCulture ) * MicrometersPerInch / PointsPerInch;
    }

    [ GeneratedRegex( @"^w(?<width>\d{1,5})h(?<height>\d{1,5})$", RegexOptions.CultureInvariant ) ]
    private static partial Regex SizeInPoints();
}
