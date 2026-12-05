namespace Vipl.BookProof.App.Print;

/// <summary>
/// One print of a revision with a profile (#446): the PDF of its pages, the PDF of its sheets, the plan those sheets were
/// written from and what the layout found. The preview shows these same immutable artifacts an output writes, so it has
/// no pagination of its own. The sheets PDF is empty where the plan names a problem.
/// </summary>
internal sealed record PrintArtifacts( ImmutableArray<byte> PagesPdf,
    ImmutableArray<byte> SheetsPdf,
    int PageCount,
    double PageWidthPoints,
    double PageHeightPoints,
    PrintImpositionPlan Sheets,
    ImmutableArray<string> Findings )
{
    internal const double MicrometersPerPoint = 25_400.0 / 72;

    internal long PageWidthMicrometers => ( long ) Math.Round( PageWidthPoints * MicrometersPerPoint );

    internal long PageHeightMicrometers => ( long ) Math.Round( PageHeightPoints * MicrometersPerPoint );

    internal double SheetWidthPoints => Sheets.Settings.SheetWidthMicrometers / MicrometersPerPoint;

    internal double SheetHeightPoints => Sheets.Settings.SheetHeightMicrometers / MicrometersPerPoint;

    /// <summary>The PDF a surface shows: the pages of the book, or the sides of its sheets.</summary>
    internal ImmutableArray<byte> Pdf( PrintPreviewSurface surface ) => surface == PrintPreviewSurface.Sheets ? SheetsPdf : PagesPdf;

    /// <summary>The size of one unit of a surface, in points.</summary>
    internal Size UnitSize( PrintPreviewSurface surface ) =>
        surface == PrintPreviewSurface.Sheets ? new( SheetWidthPoints, SheetHeightPoints ) : new( PageWidthPoints, PageHeightPoints );
}
