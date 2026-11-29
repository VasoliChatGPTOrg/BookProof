internal sealed partial class GuiSuite
{
    private void BreakChecks()
    {
        Test( "Insert thematic break splits the caret's paragraph in the draft, refuses headings and undoes the split and break together",
            () =>
        {
            const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Breaks</title></head><body><p id='first' class='prose'>Before break after.</p><h1>Title</h1></body></html>";
            var studio = OpenRevisionSource( chapter );
            var baseline = Snapshot( studio.Session.Project.After! );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Title", 2 );
            Execute( studio, "insert-thematic-break" );
            Check( buffer.Draft == chapter && studio.GlobalStatus.Text!.Contains( BookProof.Core.Localization.ErrorText.ThematicBreaksBelongBetweenBlocks ),
                "A thematic break went into a heading: " + studio.GlobalStatus.Text );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", " after", 0 );
            Execute( studio, "insert-thematic-break" );
            Check( buffer.Draft.Contains( "<p id='first' class='prose'>Before break</p><hr/><p class='prose'> after.</p>", StringComparison.Ordinal )
                && studio.GlobalStatus.Text == UiText.ThematicBreakInserted && Preserved( studio.Session.Project.After!, baseline ),
                "The thematic break did not split the paragraph in the draft: " + buffer.Draft );
            Execute( studio, "undo" );
            Check( buffer.Draft == chapter, "Undo did not remove the split and the break together: " + buffer.Draft );
            studio.CloseTestSession();
        } );

        Test( "Insert page break makes the selected paragraph start a page with EPUB CSS, keeps its text and classes and undoes in one step",
            () =>
        {
            const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Pages</title></head><body><p id='a'>Alpha text.</p><p id='b' class='lead quiet'>Second text.</p></body></html>";
            var studio = OpenRevisionSource( chapter );
            Execute( studio, "view-design" );
            var before = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var undoDepth = studio.Session.HistoryCount;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.SelectParagraph( buffer, 1 );
            Execute( studio, "insert-page-break" );
            var book = studio.Session.Project.After!;
            using ( var model = new DesignDocument( book.GetDocumentSource( "book.xhtml" ), book, "book.xhtml" ) )
            {
                var second = model.Blocks[ 1 ];
                Check( DesignDocument.ComputedValue( second, CssProperties.BreakBefore ) == "page" && DesignDocument.ComputedValue( second, CssProperties.PageBreakBefore ) == "always" && DesignDocument.ComputedValue( model.Blocks[ 0 ], CssProperties.BreakBefore ) != "page"
                    && second.ClassList.Contains( "lead" ) && second.ClassList.Contains( "quiet" ) && second.Id == "b" && second.TextContent == "Second text."
                    && !book.GetDocumentSource( "book.xhtml" ).Contains( "doc-pagebreak", StringComparison.Ordinal ),
                    "The page break was not a CSS break on the selected paragraph: " + book.GetDocumentSource( "book.xhtml" ) );
            }

            Check( studio.Session.HistoryCount == undoDepth + 1 && studio.GlobalStatus.Text == UiText.PageBreakInserted, "The page break was not one step: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == before, "Undo did not remove the page break" );
            studio.CloseTestSession();
        } );
    }
}
