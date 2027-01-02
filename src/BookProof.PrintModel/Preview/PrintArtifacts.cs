namespace Vipl.BookProof.PrintModel;

/// <summary>
/// One print of a revision with a profile (#446): the PDF of its pages, the PDF of its sheets, the plan those sheets were
/// written from, what the layout found and the text laid out on each page, by which two prints are compared (#591). The
/// preview shows these same immutable artifacts an output writes, so it has no pagination of its own. The sheets PDF is
/// empty where the plan names a problem.
/// </summary>
public sealed record PrintArtifacts( ImmutableArray<byte> PagesPdf,
    ImmutableArray<byte> SheetsPdf,
    int PageCount,
    double PageWidthPoints,
    double PageHeightPoints,
    PrintImpositionPlan Sheets,
    ImmutableArray<string> Findings,
    ImmutableArray<string> PageTexts )
{
    /// <summary>
    /// The text area of each page as the print laid it out (#591, #688), with the margins the profile or the book's <c>@page</c> rules gave
    /// that page; empty where a print does not say it.
    /// </summary>
    public ImmutableArray<PrintBox> TextAreas { get; init; } = [];

    /// <summary>Source blocks in reading order on each page, independent of page numbers and margins.</summary>
    public ImmutableArray<ImmutableArray<PrintPosition>> PageSources { get; init; } = [];

    /// <summary>The block a page begins with, and which of the pages it stands on that page is.</summary>
    public PrintPosition? PositionAt( int page )
    {
        if ( page < 0 || page >= PageSources.Length || PageSources[ page ].FirstOrDefault() is not { } source )
            return null;
        var start = page;
        while ( start > 0 && PageSources[ start - 1 ].Contains( source ) )
        {
            start --;
        }

        var end = page;
        while ( end + 1 < PageSources.Length && PageSources[ end + 1 ].Contains( source ) )
        {
            end ++;
        }

        return source with
        {
            Continuation = page - start,
            Span = end - start + 1
        };
    }

    /// <summary>
    /// The page a position stands on in this print. A block that takes more or fewer pages than where the position was taken is entered
    /// as far into it as there, since its pages hold other parts of its text now (#757).
    /// </summary>
    public int? PageFor( PrintPosition? position )
    {
        if ( position is null )
            return null;
        int? fallback = null;
        List<int> matched = [];
        for ( var page = 0; page < PageSources.Length; page ++ )
        {
            foreach ( var source in PageSources[ page ].Where( source => source.Path == position.Path ) )
            {
                if ( position.LastPage )
                {
                    fallback = page;
                    continue;
                }

                fallback ??= page;
                if ( position.Fragment is not null && source.Fragment != position.Fragment )
                    continue;
                matched.Add( page );
                break;
            }
        }

        if ( matched.Count == 0 )
            return fallback;
        var continuation = position.Span > 0 ? position.Continuation * matched.Count / position.Span : position.Continuation;
        return matched[ Math.Min( continuation, matched.Count - 1 ) ];
    }

    public const double MicrometersPerPoint = 25_400.0 / 72;

    /// <summary>The findings with their kinds and places, which the diagnostics keep without their explanations unless the book's text is included (#596).</summary>
    public ImmutableArray<PrintDiagnosticFinding> FindingRecords { get; init; } = [];

    /// <summary>The stages of the conversion where <c>debugStages</c> kept them (#596); null otherwise.</summary>
    public PrintStages? Stages { get; init; }

    /// <summary>What preparing the printed copy changed in the content documents, in reading order (#427); the book itself stays as it is.</summary>
    public ImmutableArray<PrintPreparationChange> PreparationChanges { get; init; } = [];

    /// <summary>What the PDFs of the print say of themselves, which a part taken out of them says too (#418); null where a print does not say it.</summary>
    public PrintPdfIdentity? PdfIdentity { get; init; }

    /// <summary>The paper the pages were asked for, which the book's CSS may state (#427); null where a print does not say it.</summary>
    public PrintPageSize? Paper { get; init; }

    // Keep the identity of the two PDF buffers. Comparing preview state must never scan the PDF bytes.
    public bool Equals( PrintArtifacts? other ) =>
        ReferenceEquals( this, other ) || other is not null
        && PagesPdf == other.PagesPdf && SheetsPdf == other.SheetsPdf
        && PageCount == other.PageCount && PageWidthPoints.Equals( other.PageWidthPoints ) && PageHeightPoints.Equals( other.PageHeightPoints )
        && Sheets == other.Sheets && Stages == other.Stages && PdfIdentity == other.PdfIdentity && Paper == other.Paper
        && ContentEquality.Same( Findings, other.Findings ) && ContentEquality.Same( PageTexts, other.PageTexts )
        && ContentEquality.Same( TextAreas, other.TextAreas ) && SameSources( other.PageSources )
        && ContentEquality.Same( FindingRecords, other.FindingRecords ) && ContentEquality.Same( PreparationChanges, other.PreparationChanges );

    private bool SameSources( ImmutableArray<ImmutableArray<PrintPosition>> other )
    {
        if ( PageSources == other )
            return true;
        if ( PageSources.IsDefault || other.IsDefault || PageSources.Length != other.Length )
            return false;
        return Enumerable.Range( 0, PageSources.Length ).All( page => ContentEquality.Same( PageSources[ page ], other[ page ] ) );
    }

    public override int GetHashCode() => HashCode.Combine( PagesPdf, SheetsPdf, PageCount, PageWidthPoints, PageHeightPoints, PdfIdentity, Paper );

    public long PageWidthMicrometers => ( long ) Math.Round( PageWidthPoints * MicrometersPerPoint );

    public long PageHeightMicrometers => ( long ) Math.Round( PageHeightPoints * MicrometersPerPoint );

    public double SheetWidthPoints => Sheets.Settings.SheetWidthMicrometers / MicrometersPerPoint;

    public double SheetHeightPoints => Sheets.Settings.SheetHeightMicrometers / MicrometersPerPoint;

    /// <summary>The PDF a surface shows: the pages of the book, or the sides of its sheets.</summary>
    public ImmutableArray<byte> Pdf( PrintPreviewSurface surface ) => surface == PrintPreviewSurface.Sheets ? SheetsPdf : PagesPdf;

    /// <summary>The size of one unit of a surface, in points.</summary>
    public ( double Width, double Height ) UnitSize( PrintPreviewSurface surface ) =>
        surface == PrintPreviewSurface.Sheets ? ( SheetWidthPoints, SheetHeightPoints ) : ( PageWidthPoints, PageHeightPoints );
}

/// <summary>
/// The print the preview compares its print with (#591): the print of the Original with the same profile, or of the
/// Revision with the profile before its last change; the profile it was laid out with, what it is, and the pages that differ.
/// </summary>
public sealed record PrintComparisonPrint( PrintArtifacts Artifacts, PrintProfile Profile, PrintComparisonBasis Basis, string Caption, PrintComparison Pages );

/// <summary>A source document and optional element ID or structural path in that document.</summary>
public sealed record PrintPosition( string Path, string? Fragment )
{
    /// <summary>Which of the pages the block stands on is meant, from 0.</summary>
    public int Continuation { get; init; }

    /// <summary>The count of pages the block stood on where the position was taken; 0 where it was not taken from a print.</summary>
    public int Span { get; init; }

    public bool LastPage { get; init; }
}
