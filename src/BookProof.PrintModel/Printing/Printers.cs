namespace Vipl.BookProof.PrintModel;

/// <summary>How a platform prints (#418): not at all, on the printers the application lists, or through a dialog of its own that asks everything itself.</summary>
public enum PrinterAccess
{
    None, Listed, PlatformDialog
}

/// <summary>Which sides of the paper a job uses, and over which edge the paper turns between them.</summary>
public enum PrinterSides
{
    OneSided, LongEdge, ShortEdge
}

/// <summary>A printer by the name its system knows it by, and the name to show.</summary>
public sealed record Printer( string Id, string Name, bool IsDefault = false )
{
    public override string ToString() => Name;
}

/// <summary>A paper of a printer: the name its driver uses, and the size.</summary>
public sealed record PrinterPaper( string Id, PrinterMediaSize Size, bool IsDefault = false )
{
    /// <summary>How far a paper may lie from the pages and still be theirs: drivers state sizes in whole points or tenths of a millimeter.</summary>
    private const long SizeToleranceMicrometers = 200;

    /// <summary>What the driver calls it, for a paper the catalog does not have.</summary>
    public string Name { get; init; } = Id;

    /// <summary>Whether pages of that size are pages of this paper.</summary>
    public bool Holds( PrinterMediaSize pages ) => Size.DistanceTo( pages ) <= SizeToleranceMicrometers;

    /// <summary>The catalog format this paper is, or null for one the catalog does not have. The nearest one counts, as a few formats differ by less than drivers round.</summary>
    public PaperFormat? Format => PaperCatalog.All.Where( format => Holds( SizeOf( format ) ) ).MinBy( format => Size.DistanceTo( SizeOf( format ) ) );

    private static PrinterMediaSize SizeOf( PaperFormat format ) => PrinterMediaSize.Of( format.WidthMicrometers, format.HeightMicrometers );
}

/// <summary>What a printer says it can do.</summary>
/// <param name="Papers">The papers whose size is known.</param>
/// <param name="AnyPaper">Whether it also takes paper of a stated size.</param>
/// <param name="BothSides">Whether it turns the paper itself.</param>
public sealed record PrinterCapabilities( ImmutableArray<PrinterPaper> Papers, bool AnyPaper, bool BothSides )
{
    /// <summary>A printer that says nothing of itself: it is not refused anything.</summary>
    public static PrinterCapabilities Unknown { get; } = new( [], AnyPaper: true, BothSides: true );

    /// <summary>The widest strip along an edge of its paper that the printer leaves blank, in micrometers; null where it does not say.</summary>
    public long? UnprintableEdge { get; init; }

    /// <summary>The paper of that size, in the driver's name for it or as a stated size; null where the printer has none.</summary>
    public PrinterPaper? PaperOf( PrinterMediaSize size ) =>
        Papers.FirstOrDefault( paper => paper.Holds( size ) ) ?? ( AnyPaper ? new( "", size ) : null );

    /// <summary>
    /// The formats, in their order, that are papers of this printer (#415). It only narrows what a picker lists when a person asks for it: a PDF can
    /// still use any catalog or custom size.
    /// </summary>
    public ImmutableArray<PaperFormat> Supported( IEnumerable<PaperFormat> formats )
    {
        var offered = Papers.Select( paper => paper.Format ).ToHashSet();
        return [ .. formats.Where( offered.Contains ) ];
    }

    /// <summary>The paper a job starts with: the one of its pages, otherwise the one the printer has loaded.</summary>
    public PrinterPaper? PaperFor( PrinterMediaSize pages ) => PaperOf( pages ) ?? Papers.FirstOrDefault( paper => paper.IsDefault ) ?? Papers.FirstOrDefault();
}

/// <summary>What is asked of a printer.</summary>
/// <param name="Printer">The printer; null where the platform's own dialog chooses it.</param>
/// <param name="Title">The name of the job in the printer's queue.</param>
/// <param name="Copies">How many times the whole output is printed, copy after copy.</param>
/// <param name="Sides">The sides of the paper to print on.</param>
/// <param name="Paper">The paper to print on; null leaves it to the printer.</param>
/// <param name="FitsPaper">Whether each page is scaled to what the printer can reach on that paper; otherwise it keeps its size, in the middle of the paper.</param>
public sealed record PrintJob( Printer? Printer, string Title, int Copies, PrinterSides Sides, PrinterPaper? Paper, bool FitsPaper )
{
    /// <summary>A job for a platform whose dialog asks for everything but the pages.</summary>
    public static PrintJob ForPlatformDialog( string title ) => new( null, title, Copies: 1, PrinterSides.OneSided, null, FitsPaper: false );
}

/// <summary>The printers of the platform the application runs on.</summary>
public interface IPrinters
{
    PrinterAccess Access { get; }

    /// <summary>The installed printers, the default one first; none where the platform does not name them.</summary>
    Task<ImmutableArray<Printer>> ListAsync( CancellationToken cancellationToken ) => Task.FromResult( ImmutableArray<Printer>.Empty );

    Task<PrinterCapabilities> CapabilitiesAsync( Printer printer, CancellationToken cancellationToken ) => Task.FromResult( PrinterCapabilities.Unknown );

    /// <summary>Hands the pages of a PDF to the printer. It returns when the printer's queue has them, not when they are on paper.</summary>
    /// <exception cref="BookOperationRefusedException">The printer or its queue refused the job.</exception>
    Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken );
}

/// <summary>A platform without printers: a print can only be saved as a PDF.</summary>
public sealed class NoPrinters : IPrinters
{
    public PrinterAccess Access => PrinterAccess.None;

    public Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken ) =>
        throw new BookOperationRefusedException( PrintModelText.NoPrinterService );
}
