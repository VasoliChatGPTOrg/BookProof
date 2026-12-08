namespace Vipl.BookProof.App.Print;

/// <summary>
/// One print of a revision with a profile (#446): the PDF of its pages, the PDF of its sheets, the plan those sheets were
/// written from, what the layout found and the text laid out on each page, by which two prints are compared (#591). The
/// preview shows these same immutable artifacts an output writes, so it has no pagination of its own. The sheets PDF is
/// empty where the plan names a problem.
/// </summary>
internal sealed record PrintArtifacts( ImmutableArray<byte> PagesPdf,
    ImmutableArray<byte> SheetsPdf,
    int PageCount,
    double PageWidthPoints,
    double PageHeightPoints,
    PrintImpositionPlan Sheets,
    ImmutableArray<string> Findings,
    ImmutableArray<string> PageTexts )
{
    internal const double MicrometersPerPoint = 25_400.0 / 72;

    /// <summary>The findings with their kinds and places, which the diagnostics keep without their explanations unless the book's text is included (#596).</summary>
    internal ImmutableArray<PrintDiagnosticFinding> FindingRecords { get; init; } = [];

    /// <summary>The stages of the conversion where <c>debugStages</c> kept them (#596); null otherwise.</summary>
    internal PrintStages? Stages { get; init; }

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

/// <summary>
/// The print the preview compares its print with (#591): the print of the Original with the same profile, or of the
/// Revision with the profile before its last change; the profile it was laid out with, what it is, and the pages that differ.
/// </summary>
internal sealed record PrintComparisonPrint( PrintArtifacts Artifacts, PrintProfile Profile, PrintComparisonBasis Basis, string Caption, PrintComparison Pages );
