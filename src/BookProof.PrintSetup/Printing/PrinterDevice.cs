using System.Buffers.Binary;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// A paper as a printer that draws page by page sees it (#418), in its own pixels: how many make an inch, the whole paper, and the part of it
/// the printer can reach. The printer counts from the corner of that part, not of the paper.
/// </summary>
public readonly record struct PrinterDevice( PixelSize PerInch, PixelSize Paper, PixelRect Printable )
{
    private const double PointsPerInch = 72;

    /// <summary>The widest strip along an edge that stays blank, in micrometers.</summary>
    public long UnprintableEdge => Math.Max(
        Micrometers( Math.Max( Printable.X, Paper.Width - Printable.Right ), PerInch.Width ),
        Micrometers( Math.Max( Printable.Y, Paper.Height - Printable.Bottom ), PerInch.Height ) );

    /// <summary>
    /// Where a page of that size, in points, stands: in the middle of the paper at its own size, or as large as the part the printer reaches. A page
    /// that lies across the paper is turned.
    /// </summary>
    public ( PixelRect Place, bool Turned ) Place( Size page, bool fits )
    {
        var turned = Math.Sign( page.Width - page.Height ) * Math.Sign( Paper.Width - Paper.Height ) < 0;
        var laid = turned ? new( page.Height, page.Width ) : page;
        double width = laid.Width / PointsPerInch * PerInch.Width, height = laid.Height / PointsPerInch * PerInch.Height;
        if ( fits )
        {
            var scale = Math.Min( Printable.Width / width, Printable.Height / height );
            width *= scale;
            height *= scale;
        }

        var middle = fits ? Printable.Center - Printable.Position : new PixelPoint( Paper.Width / 2, Paper.Height / 2 ) - Printable.Position;
        PixelSize size = new( ( int ) Math.Round( width ), ( int ) Math.Round( height ) );
        return ( new( new( middle.X - size.Width / 2, middle.Y - size.Height / 2 ), size ), turned );
    }

    private static long Micrometers( int pixels, int perInch ) => perInch == 0 ? 0 : pixels * PaperUnits.MicrometersPerInch / perInch;
}

/// <summary>What a job asks of a driver that takes it in the public part of a DEVMODEW structure (#418).</summary>
public static class PrinterDriverMode
{
    /// <summary>The structure states a paper by its own size with this number.</summary>
    public const int PaperByItsSize = 256;

    private const int FieldsAt = 72, OrientationAt = 76, PaperAt = 78, PaperLengthAt = 80, PaperWidthAt = 82, CopiesAt = 86, SidesAt = 94;

    private const int StatesOrientation = 0x1, StatesPaper = 0x2, StatesPaperLength = 0x4, StatesPaperWidth = 0x8, StatesCopies = 0x100, StatesSides = 0x1000;

    /// <summary>The structure counts in tenths of a millimeter.</summary>
    private const int MicrometersPerTenth = 100;

    /// <summary>The number of the paper the driver is set to.</summary>
    public static int PaperOf( ReadOnlySpan<byte> mode ) => BinaryPrimitives.ReadInt16LittleEndian( mode[ PaperAt .. ] );

    /// <summary>
    /// Writes the job into the mode, keeping what else the driver has there. The copies are printed one after another by the job itself, because
    /// not every driver collates them.
    /// </summary>
    public static void Apply( Span<byte> mode, PrintJob job, bool landscape )
    {
        var states = StatesOrientation | StatesCopies | StatesSides;
        Write( mode, OrientationAt, landscape ? 2 : 1 );
        Write( mode, CopiesAt, 1 );
        Write( mode, SidesAt, job.Sides switch
        {
            PrinterSides.LongEdge => 2,
            PrinterSides.ShortEdge => 3,
            _ => 1
        } );
        if ( job.Paper is { } paper )
        {
            states |= StatesPaper;
            var named = short.TryParse( paper.Id, out var number );
            Write( mode, PaperAt, named ? number : PaperByItsSize );
            if ( !named )
            {
                states |= StatesPaperLength | StatesPaperWidth;
                Write( mode, PaperLengthAt, ( int ) ( paper.Size.HeightMicrometers / MicrometersPerTenth ) );
                Write( mode, PaperWidthAt, ( int ) ( paper.Size.WidthMicrometers / MicrometersPerTenth ) );
            }
        }

        BinaryPrimitives.WriteInt32LittleEndian( mode[ FieldsAt .. ], BinaryPrimitives.ReadInt32LittleEndian( mode[ FieldsAt .. ] ) | states );
        return;

        static void Write( Span<byte> mode, int at, int value ) => BinaryPrimitives.WriteInt16LittleEndian( mode[ at .. ], ( short ) value );
    }

    /// <summary>The pages a job draws, in order, counted from zero; null is an empty side, so that no copy starts on the back of the one before it.</summary>
    public static IEnumerable<int?> Pages( int count, PrintJob job )
    {
        var filled = job.Sides != PrinterSides.OneSided && count % 2 == 1;
        for ( var copy = 1; copy <= job.Copies; copy ++ )
        {
            for ( var page = 0; page < count; page ++ )
            {
                yield return page;
            }

            if ( filled && copy < job.Copies )
            {
                yield return null;
            }
        }
    }
}
