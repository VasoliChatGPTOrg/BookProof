namespace Vipl.BookProof.PrintModel;

/// <summary>The group a paper format is listed under in the catalog.</summary>
public enum PaperFamily
{
    IsoA, IsoB, JisB, Envelope, NorthAmerican, BookTrim, Custom
}

/// <summary>
/// One physical format: a trim or sheet size in whole micrometers, portrait (the width is the shorter edge), with the
/// standard that defines it and the other names it is known by. A historical format is defined by a withdrawn standard
/// and stays listed under that label.
/// </summary>
public sealed record PaperFormat( string Id,
    string Name,
    PaperFamily Family,
    long WidthMicrometers,
    long HeightMicrometers,
    string Standard,
    ImmutableArray<string> Aliases,
    bool Historical )
{
    public bool IsCustom => Family == PaperFamily.Custom;
}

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
