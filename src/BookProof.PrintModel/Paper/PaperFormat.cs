namespace Vipl.BookProof.PrintModel;

/// <summary>The group a paper format is listed under in the catalog; each group names its source (#415).</summary>
public enum PaperFamily
{
    IsoA, IsoB, JisB, IsoUntrimmed, Envelope, NorthAmerican, Architectural, Canadian, Chinese, Swedish, BookTrim, Photo, Card, Custom
}

/// <summary>
/// Whether a format is defined by a current standard, by a withdrawn one, only by trade convention, or by a person's own
/// dimensions (#415). A trade name is a convention: printers and publishers do not all cut it to one size.
/// </summary>
public enum PaperStatus
{
    Standard, Withdrawn, Convention, Custom
}

/// <summary>
/// What a sheet of a format is used as (#415): a sheet or page at its final size, untrimmed stock that is cut to a
/// smaller trim after printing and leaves room for bleed, or an envelope rather than book stock.
/// </summary>
public enum PaperUse
{
    Sheet, UntrimmedStock, Envelope
}

/// <summary>
/// One physical format: a trim or sheet size in whole micrometers, portrait (the width is the shorter edge), with the
/// standard that defines it and the other names it is known by. A withdrawn format stays listed under its standard, and
/// <see cref="CurrentStandard"/> names a national standard that still specifies it where one is verified.
/// </summary>
public sealed record PaperFormat( string Id,
    string Name,
    PaperFamily Family,
    long WidthMicrometers,
    long HeightMicrometers,
    string Standard,
    ImmutableArray<string> Aliases,
    PaperStatus Status,
    PaperUse Use = PaperUse.Sheet,
    string CurrentStandard = "" )
{
    public bool IsCustom => Family == PaperFamily.Custom;

    /// <summary>Whether the standard that defines the format is withdrawn.</summary>
    public bool Historical => Status == PaperStatus.Withdrawn;
}

/// <summary>
/// A group of catalog formats and where its dimensions come from (#415): the source with its version, the reference the
/// dimensions were verified against, and the terms the data is used under.
/// </summary>
public sealed record PaperFormatGroup( PaperFamily Family, PaperUse Use, string Source, string Reference, string License );

/// <summary>The physical units a size is shown and typed in. Device pixels are not one of them: they need a device.</summary>
public enum PaperUnit
{
    Millimeter, Centimeter, Inch, Point, Pica, Didot, Cicero
}

/// <summary>
/// Converts sizes between whole micrometers and the display units. Each unit is an exact ratio of micrometers, so a
/// size converted there and back is the same size: the inch is 25.4 mm, the point 1/72 inch, the pica 12 points, the
/// Didot point 0.376065 mm and the cicero 12 Didot points.
/// </summary>
public static class PaperUnits
{
    public const long MicrometersPerInch = 25_400;

    private const int PointsPerInch = 72;

    private const int PointsPerPica = 12;

    /// <summary>The Didot point in nanometers, so that it stays a whole number.</summary>
    private const long DidotNanometers = 376_065;

    private const int NanometersPerMicrometer = 1_000;

    private const int DidotsPerCicero = 12;

    /// <summary>The unit a profile's unit setting names, or null for one that is not a physical unit.</summary>
    public static PaperUnit? Parse( string setting ) => setting switch
    {
        "mm" => PaperUnit.Millimeter,
        "cm" => PaperUnit.Centimeter,
        "in" => PaperUnit.Inch,
        "pt" => PaperUnit.Point,
        "pc" => PaperUnit.Pica,
        "didot" => PaperUnit.Didot,
        "cicero" => PaperUnit.Cicero,
        _ => null
    };

    /// <summary>The abbreviation the unit is written with; it is the same in every language.</summary>
    public static string Symbol( PaperUnit unit ) => unit switch
    {
        PaperUnit.Millimeter => "mm",
        PaperUnit.Centimeter => "cm",
        PaperUnit.Inch => "in",
        PaperUnit.Point => "pt",
        PaperUnit.Pica => "pc",
        PaperUnit.Didot => "dd",
        _ => "cc"
    };

    public static decimal FromMicrometers( long micrometers, PaperUnit unit )
    {
        var ( numerator, denominator ) = Ratio( unit );
        return ( decimal ) micrometers * denominator / numerator;
    }

    /// <summary>The nearest whole micrometer; half a micrometer rounds away from zero.</summary>
    public static long ToMicrometers( decimal value, PaperUnit unit )
    {
        var ( numerator, denominator ) = Ratio( unit );
        return ( long ) Math.Round( value * numerator / denominator, MidpointRounding.AwayFromZero );
    }

    /// <summary>Micrometers in one unit as numerator over denominator.</summary>
    private static ( long Numerator, long Denominator ) Ratio( PaperUnit unit ) => unit switch
    {
        PaperUnit.Millimeter => ( 1_000, 1 ),
        PaperUnit.Centimeter => ( 10_000, 1 ),
        PaperUnit.Inch => ( MicrometersPerInch, 1 ),
        PaperUnit.Point => ( MicrometersPerInch, PointsPerInch ),
        PaperUnit.Pica => ( MicrometersPerInch * PointsPerPica, PointsPerInch ),
        PaperUnit.Didot => ( DidotNanometers, NanometersPerMicrometer ),
        _ => ( DidotNanometers * DidotsPerCicero, NanometersPerMicrometer )
    };
}
