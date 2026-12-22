namespace Vipl.BookProof.Print;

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
    /// <param name="plan">The plan of the sheets.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    public static ImmutableArray<PrintSheetMark> Of( PrintImpositionPlan plan, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( plan );
        var folds = plan.Settings.Folds;
        var block = plan.Block( pageWidthMicrometers, pageHeightMicrometers );
        var ( left, top, right, bottom ) = ( block.Left, block.Top, block.Left + block.Width, block.Top + block.Height );

        // The edges the sheet is cut along: each page's edges on a grid, only the block's around folded pages.
        var cutsAcross = folds ? [ left, right ] : Edges( left, block.PagesAcross, block.PageWidth );
        var cutsDown = Edges( top, block.PagesDown, block.PageHeight );

        // The marks keep their length and their distance from the bleed at every scale of the pages (#419).
        var near = block.Bleed + PrintImpositionSettings.MarkGapMicrometers;
        var far = near + PrintImpositionSettings.MarkLengthMicrometers;
        List<PrintSheetMark> marks = [];
        foreach ( var x in cutsAcross )
        {
            marks.AddRange( Vertical( x, false ) );
        }

        foreach ( var y in cutsDown )
        {
            marks.Add( new( false, left - near, y, left - far, y ) );
            marks.Add( new( false, right + near, y, right + far, y ) );
        }

        if ( folds )
        {
            marks.AddRange( Vertical( left + block.Width / 2, true ) );
        }

        return [ .. marks ];

        IEnumerable<PrintSheetMark> Vertical( long x, bool fold ) =>
        [
            new( fold, x, top - near, x, top - far ),
            new( fold, x, bottom + near, x, bottom + far )
        ];

        // The leading and trailing edge of every page in a row or column, each once where pages meet without a gutter.
        long[] Edges( long start, int pages, long pageLength ) =>
        [
            .. Enumerable.Range( 0, pages )
                .SelectMany( index => new[]
                {
                    start + index * ( pageLength + block.Gutter ), start + index * ( pageLength + block.Gutter ) + pageLength
                } )
                .Distinct()
        ];
    }
}
