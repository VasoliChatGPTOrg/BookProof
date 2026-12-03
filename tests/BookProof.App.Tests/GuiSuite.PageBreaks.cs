namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>
    /// A chapter with front matter, a printed page marker between paragraphs, one inside a paragraph and one at the start of a
    /// paragraph.
    /// </summary>
    private const string PrintedPagesChapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Printed</title></head><body>"
        + "<p>Front matter before the first printed page.</p>"
        + "<span role='doc-pagebreak' id='page1' aria-label='1'></span>"
        + "<p>The first printed page opens here.</p>"
        + "<p>A paragraph whose text turns the page<span role='doc-pagebreak' id='page2' aria-label='2'></span> and continues on the second page.</p>"
        + "<p>More text on page two.</p>"
        + "<p><span role='doc-pagebreak' id='page3' aria-label='3'></span>Page three opens with this paragraph.</p>"
        + "</body></html>";

    private static DocumentFlowPanel RevisionFlow( StudioWindow studio )
    {
        studio.UpdateLayout();
        return studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single();
    }

    private static Control RevisionBlock( StudioWindow studio, int index ) =>
        studio.Views[ BookSide.Revision ].DesignBlocks.Single( entry => entry.Key == ( "book.xhtml", index ) ).Value;

    private static Rect BlockBounds( Control block, DocumentFlowPanel flow ) => new( block.TranslatePoint( default, flow )!.Value, block.Bounds.Size );

    private void PageBreakChecks()
    {
        Test( "Pages open a sheet at each of the book's printed page markers, which continuous flows draw as zigzag or plain lines",
            () =>
        {
            var studio = OpenRevisionSource( PrintedPagesChapter );
            Execute( studio, "view-design", "pages" );
            var flow = RevisionFlow( studio );
            var marks = flow.PrintedMarks;
            Check( marks.Select( mark => mark.Break.Label ).SequenceEqual( [ "1", "2", "3" ] ) && marks.Select( mark => mark.OpensItem ).SequenceEqual( [ true, false, true ] ),
                "The printed page markers were not placed on their blocks: " + string.Join( ", ", marks.Select( mark => $"{mark.Break} opens {mark.OpensItem}" ) ) );
            Check( flow.PageCount == 4 && flow.SheetLabels.SequenceEqual( [ null, "1", "2", "3" ] ),
                $"Pages did not open a sheet at each printed page marker: {flow.PageCount} sheets labelled {string.Join( ", ", flow.SheetLabels.Select( label => label ?? "-" ) )}" );
            Check( new ( int Block, int Sheet )[]
            {
                ( 0, 1 ), ( 1, 2 ), ( 2, 3 ), ( 3, 3 ), ( 4, 4 )
            }.All( entry => flow.SheetAt( BlockBounds( RevisionBlock( studio, entry.Block ), flow ).Top ) == entry.Sheet ),
                "A paragraph was not on the sheet of the printed page that begins in it or before it" );

            SaveCapture( studio, "page-breaks-pages.png" );
            var turning = BlockBounds( RevisionBlock( studio, 2 ), flow );
            var inside = flow.BreakPosition( marks[ 1 ] );
            Check( inside is { Column: { } column } position && position.Top >= turning.Top - 1 && position.Top < turning.Bottom && column > turning.Left + 1 && position.LineHeight > 0,
                $"The marker inside a paragraph was not placed at its text position: {inside} in {turning}" );

            Execute( studio, "continuous" );
            flow = RevisionFlow( studio );
            var before = BlockBounds( RevisionBlock( studio, 0 ), flow );
            var opened = BlockBounds( RevisionBlock( studio, 1 ), flow );
            var between = flow.BreakPosition( flow.PrintedMarks[ 0 ] );
            Check( flow.PageCount == 1 && flow.PageBreaks == PageBreakDisplay.Zigzag && between is { Column: null } line && line.Top > before.Bottom && line.Top < opened.Top,
                $"Continuous flow did not draw the marker between its paragraphs: {flow.PageCount} sheets, {between} between {before} and {opened}" );
            SaveCapture( studio, "page-breaks-zigzag.png" );
            var zigzag = RenderPixels( flow, 1, out var stride );

            Execute( studio, "page-breaks-line" );
            flow = RevisionFlow( studio );
            var plain = RenderPixels( flow, 1, out _ );
            Execute( studio, "page-breaks-hidden" );
            flow = RevisionFlow( studio );
            var hidden = RenderPixels( flow, 1, out _ );
            var band = new PixelRect( ( int ) opened.Left, ( int ) ( between!.Value.Top - 4 ), ( int ) opened.Width, 9 );
            Check( studio.State.PageBreaks == PageBreakDisplay.Hidden && flow.PageBreaks == PageBreakDisplay.Hidden
                && MenuChecked( studio, "page-breaks-hidden" ) && !MenuChecked( studio, "page-breaks-zigzag" ) && !MenuChecked( studio, "page-breaks-line" ),
                "The page break commands did not choose and show the hidden display" );
            Check( Differs( zigzag, hidden, stride, band ) && Differs( plain, hidden, stride, band ) && Differs( zigzag, plain, stride, band ),
                "The zigzag, plain and hidden page breaks did not draw differently between the paragraphs" );
            Check( !studio.Session.HasDrafts && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == PrintedPagesChapter,
                "Showing printed page breaks changed the book" );
            studio.CloseTestSession();
        } );

        Test( "A book without printed page markers keeps one sheet in Pages however long it is",
            () =>
        {
            var paragraphs = string.Concat( Enumerable.Range( 1, 60 ).Select( index => $"<p>Paragraph {index} of a long chapter without printed page markers, long enough to fill several screens.</p>" ) );
            var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Unmarked</title></head><body>" + paragraphs + "</body></html>" );
            Execute( studio, "view-design", "pages" );
            var flow = RevisionFlow( studio );
            Check( flow.PrintedMarks.Count == 0 && flow.PageCount == 1 && flow.Bounds.Height > studio.Views[ BookSide.Revision ].DesignScroll!.Viewport.Height * 2,
                $"BookProof invented page breaks for a book without markers: {flow.PageCount} sheets" );
            studio.CloseTestSession();
        } );
    }

    /// <summary>Whether two renders of the same size differ anywhere inside the area.</summary>
    private static bool Differs( byte[] first, byte[] second, int stride, PixelRect area )
    {
        for ( var y = Math.Max( 0, area.Y ); y < area.Bottom && ( y + 1 ) * stride <= Math.Min( first.Length, second.Length ); y ++ )
        {
            for ( var x = Math.Max( 0, area.X ) * BytesPerPixel; x < area.Right * BytesPerPixel && x < stride; x ++ )
            {
                if ( first[ y * stride + x ] != second[ y * stride + x ] )
                    return true;
            }
        }

        return false;
    }
}
