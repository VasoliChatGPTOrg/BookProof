namespace Vipl.BookProof.Print;

/// <summary>The print engine of the desktop application; the single-view heads supply their own member set, which has none.</summary>
public static class PrintEngine
{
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
            PageSources = [ .. pages.Select( page => page.TextRuns.Select( run => run.Source ).OfType<StructureAnchor>()
                .Select( source => new PrintPosition( source.Path, source.Fragment ) ).Distinct().ToImmutableArray() ) ],
            FindingRecords = [ .. output.Layout.Findings.Select( finding => new PrintDiagnosticFinding( finding.Kind.ToString(), finding.Message, finding.DocumentPath, finding.PageIndex ) ) ],
            Stages = output.Stages,
            Paper = output.Paper,
            PreparationChanges = output.PreparationChanges
        };
    }
}
