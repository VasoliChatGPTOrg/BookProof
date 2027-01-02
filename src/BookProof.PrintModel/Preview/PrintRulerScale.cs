namespace Vipl.BookProof.PrintModel;

/// <summary>How long a mark of a ruler is: a numbered one, the one halfway between two of them, or one of the others.</summary>
public enum PrintRulerMarkKind
{
    Numbered, Halfway, Other
}

/// <summary>One mark of a ruler: its value in the unit of the ruler and where it stands from the origin, in micrometres.</summary>
public readonly record struct PrintRulerMark( decimal Value, long Micrometers, PrintRulerMarkKind Kind );

/// <summary>
/// The division of a ruler beside a page of the print preview (#418, #757): which marks have a number and how many parts
/// lie between two of them, so that the numbers and the marks keep their distance on screen at every scale.
/// </summary>
/// <param name="Unit">The unit the ruler counts in.</param>
/// <param name="Numbered">The distance of two numbered marks, in the unit.</param>
/// <param name="Parts">The parts between two numbered marks.</param>
public readonly record struct PrintRulerScale( PaperUnit Unit, decimal Numbered, int Parts )
{
    /// <summary>The least distance on screen between two numbered marks, and between any two marks.</summary>
    public const double NumberedPixels = 44, MarkPixels = 3.5;

    private const decimal SmallestNumbered = .25m;

    /// <summary>The steps a unit that is divided by ten is counted in.</summary>
    private static ImmutableArray<decimal> DecimalSteps { get; } = [ .1m, .2m, .5m, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000 ];

    /// <summary>The steps of an inch, which is halved down to its sixteenth.</summary>
    private static ImmutableArray<decimal> InchSteps { get; } = [ .0625m, .125m, .25m, .5m, 1, 2, 5, 10, 20, 50, 100, 200 ];

    /// <summary>The steps of a pica and a cicero, which are twelve points: quarters and halves of one are whole points.</summary>
    private static ImmutableArray<decimal> TwelvePointSteps { get; } = [ .25m, .5m, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000 ];

    /// <summary>The division of a ruler in a unit at a scale.</summary>
    public static PrintRulerScale Create( PaperUnit unit, double pixelsPerMicrometer )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero( pixelsPerMicrometer );
        var steps = unit switch
        {
            PaperUnit.Inch => InchSteps,
            PaperUnit.Pica or PaperUnit.Cicero => TwelvePointSteps,
            _ => DecimalSteps
        };
        var numbered = steps.FirstOrDefault( step => step >= SmallestNumbered && Pixels( step ) >= NumberedPixels, steps[ ^ 1 ] );
        var part = steps.FirstOrDefault( step => Pixels( step ) >= MarkPixels && numbered % step == 0, numbered );
        return new( unit, numbered, ( int ) ( numbered / part ) );

        double Pixels( decimal step ) => PaperUnits.ToMicrometers( step, unit ) * pixelsPerMicrometer;
    }

    /// <summary>The marks from one place of a length to another, both in micrometres from the origin.</summary>
    public IEnumerable<PrintRulerMark> Marks( long from, long to )
    {
        var ( first, last ) = ( Index( from, true ), Index( to, false ) );
        for ( var index = first; index <= last; index ++ )
        {
            var value = index * Numbered / Parts;
            var kind = index % Parts == 0 ? PrintRulerMarkKind.Numbered
                : index * 2 % Parts == 0 ? PrintRulerMarkKind.Halfway
                : PrintRulerMarkKind.Other;
            yield return new( value, PaperUnits.ToMicrometers( value, Unit ), kind );
        }
    }

    private long Index( long micrometers, bool up )
    {
        var place = PaperUnits.FromMicrometers( micrometers, Unit ) * Parts / Numbered;
        return ( long ) ( up ? Math.Ceiling( place ) : Math.Floor( place ) );
    }
}
