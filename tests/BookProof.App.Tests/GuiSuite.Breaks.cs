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
    }
}
