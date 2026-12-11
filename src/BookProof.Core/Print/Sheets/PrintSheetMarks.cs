namespace Vipl.BookProof.Core;

/// <summary>A printer's mark on a side of a sheet, from one end to the other in micrometres before the side is turned: a crop mark where the sheet is cut, or a fold mark where it is folded.</summary>
public readonly record struct PrintSheetMark( bool Fold, long X1, long Y1, long X2, long Y2 );

/// <summary>
/// The crop and fold marks of a side (<c>cropMarks</c>, "Crop &amp; fold marks"; #462, #597). Every line the sheet is cut
/// along has a short mark beyond each end of the block of pages, and a folded sheet has a mark beyond each end of its fold.
/// The marks start outside the bleed, so that neither the trim nor the bleed is drawn over. Pages of a grid are cut apart,
/// so every edge of every page has its marks; the pages of a folded sheet are cut only around the block.
/// </summary>
public static class PrintSheetMarks
{
    /// <summary>The length of a mark and its distance from the bleed of the block it marks: 5 mm and 2 mm.</summary>
    private const long MarkLengthMicrometers = 5_000, MarkGapMicrometers = 2_000;

    /// <param name="plan">The plan of the sheets.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    public static ImmutableArray<PrintSheetMark> Of( PrintImpositionPlan plan, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( plan );
        var settings = plan.Settings;
        var gutter = settings.GutterMicrometers;
        var ( blockWidth, blockHeight ) = ( PrintImpositionPlan.BlockLength( settings.PagesAcross, pageWidthMicrometers, gutter ),
            PrintImpositionPlan.BlockLength( settings.PagesDown, pageHeightMicrometers, gutter ) );
        var ( left, top ) = ( ( settings.SheetWidthMicrometers - blockWidth ) / 2, ( settings.SheetHeightMicrometers - blockHeight ) / 2 );

        // The edges the sheet is cut along: each page's edges on a grid, only the block's around folded pages.
        var cutsAcross = settings.Folds ? new[] { left, left + blockWidth } : Edges( left, settings.PagesAcross, pageWidthMicrometers );
        var cutsDown = Edges( top, settings.PagesDown, pageHeightMicrometers );
        var reach = settings.BleedMicrometers + MarkGapMicrometers;
        List<PrintSheetMark> marks = [];
        foreach ( var x in cutsAcross )
        {
            marks.AddRange( Vertical( x, false ) );
        }

        foreach ( var y in cutsDown )
        {
            marks.Add( new( false, left - reach, y, left - reach - MarkLengthMicrometers, y ) );
            marks.Add( new( false, left + blockWidth + reach, y, left + blockWidth + reach + MarkLengthMicrometers, y ) );
        }

        if ( settings.Folds )
        {
            marks.AddRange( Vertical( left + blockWidth / 2, true ) );
        }

        return [ .. marks ];

        IEnumerable<PrintSheetMark> Vertical( long x, bool fold ) =>
        [
            new( fold, x, top - reach, x, top - reach - MarkLengthMicrometers ),
            new( fold, x, top + blockHeight + reach, x, top + blockHeight + reach + MarkLengthMicrometers )
        ];

        // The leading and trailing edge of every page in a row or column, each once where pages meet without a gutter.
        long[] Edges( long start, int pages, long pageLength ) =>
        [
            .. Enumerable.Range( 0, pages )
                .SelectMany( index => new[]
                {
                    start + index * ( pageLength + gutter ), start + index * ( pageLength + gutter ) + pageLength
                } )
                .Distinct()
        ];
    }
}
