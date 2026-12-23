using Vipl.BookProof.Print.Pdf;

namespace Vipl.BookProof.Print;

/// <summary>The print engine of the desktop application; the single-view heads supply their own member set, which has none.</summary>
public static class PrintEngine
{
    private const int LengthStep = 10;

    /// <summary>Whether this platform can lay out and write a print.</summary>
    public static bool IsSupported => true;

    /// <summary>The font families the print engine finds installed, with their embedding rights (#592).</summary>
    public static PrintFontCatalog InstalledFonts => PrintFonts.Installed;

    /// <summary>Lays out the pages and imposes the sheets of a snapshot with a profile, off the caller's thread; the snapshot and profile are only read.</summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<PrintArtifacts> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken ) => RenderAsync( book, profile, [], cancellationToken );

    /// <summary>
    /// Lays out and imposes a print like <see cref="RenderAsync(BookSnapshot, PrintProfile, CancellationToken)"/> with the fonts a host bundles for a platform without installed
    /// fonts (#567). A book whose pages progress from right to left is bound on its right edge, in its pages and on its sheets, unless the profile states the edge (#618).
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static async Task<PrintArtifacts> RenderAsync( BookSnapshot book, PrintProfile profile, ImmutableArray<PrintBundledFont> bundledFonts, CancellationToken cancellationToken )
    {
        profile = PrintMargins.ForBook( profile, book );
        var output = await BookPrintService.RenderAsync( book, profile, bundledFonts, cancellationToken ).ConfigureAwait( false );
        var imposed = await PrintImposer.ImposeAsync( output, profile, cancellationToken ).ConfigureAwait( false );
        var pages = output.Layout.Pages;
        return new( output.Pdf,
            imposed.Pdf,
            pages.Length,
            pages.IsEmpty ? 0 : pages[ 0 ].WidthPoints,
            pages.IsEmpty ? 0 : pages[ 0 ].HeightPoints,
            imposed.Plan,
            [ .. output.Layout.Findings.Select( finding => finding.Message ) ],
            [ .. pages.Select( page => string.Join( '\n', page.TextRuns.Select( run => run.Text ) ) ) ] )
        {
            TextAreas = [ .. pages.Select( page => new PrintBox( Micrometers( page.TextArea.Left ), Micrometers( page.TextArea.Top ), Micrometers( page.TextArea.Width ), Micrometers( page.TextArea.Height ) ) ) ],
            PageSources = [ .. pages.Select( page => page.TextRuns.Select( run => run.Source ).OfType<StructureAnchor>()
                .Select( source => new PrintPosition( source.Path, source.Fragment ) ).Distinct().ToImmutableArray() ) ],
            FindingRecords = [ .. output.Layout.Findings.Select( finding => new PrintDiagnosticFinding( finding.Kind.ToString(), finding.Message, finding.DocumentPath, finding.PageIndex ) ) ],
            Stages = output.Stages,
            PdfIdentity = output.PdfIdentity,
            Paper = output.Paper,
            PreparationChanges = output.PreparationChanges
        };
    }

    /// <summary>A length of the layout to a hundredth of a millimeter: the engine computes in points, and a margin the profile states must come back as it is stated.</summary>
    private static long Micrometers( double points ) => ( long ) Math.Round( points * PrintArtifacts.MicrometersPerPoint / LengthStep ) * LengthStep;

    /// <summary>
    /// The PDF of a part of a print (#418), taken out of the finished PDF of its pages or sheets off the caller's thread; nothing is laid out again.
    /// </summary>
    /// <param name="print">A print this engine laid out, whose surface has a PDF.</param>
    /// <param name="part">The units to take, at least one.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<ImmutableArray<byte>> TakeAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken ) =>
        Task.Run( () => PrintPdfPart.WriteAsync( print, part, cancellationToken ), cancellationToken );
}
