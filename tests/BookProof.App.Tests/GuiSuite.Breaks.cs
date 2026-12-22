using System.Text.RegularExpressions;
using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    [ GeneratedRegex( "doc-pagebreak" ) ]
    private static partial Regex PageBreakRole();

    /// <summary>Runs a page marker command at <paramref name="text"/> in Code and returns the target its editor was offered.</summary>
    private static SourcePageMarkerTarget? OfferedPageMarker( StudioWindow studio, string text, string command, Func<SourcePageMarkerTarget, PageMarkerEdit?> answer )
    {
        SourcePageMarkerTarget? offered = null;
        studio.DialogAnswers.PageMarker = ( target, _ ) =>
        {
            offered = target;
            return Task.FromResult( answer( target ) );
        };
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", text, 0 );
        Execute( studio, command );
        return offered;
    }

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
            Check( buffer.Draft == chapter && studio.GlobalStatus.Text!.Contains( BlockEditingErrors.ThematicBreaksBelongBetweenBlocks ),
                "A thematic break went into a heading: " + studio.GlobalStatus.Text );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", " after", 0 );
            Execute( studio, "insert-thematic-break" );
            Check( buffer.Draft.Contains( "<p id='first' class='prose'>Before break</p><hr/><p class='prose'> after.</p>", StringComparison.Ordinal )
                && studio.GlobalStatus.Text == RichContentText.ThematicBreakInserted && Preserved( studio.Session.Project.After!, baseline ),
                "The thematic break did not split the paragraph in the draft: " + buffer.Draft );
            Execute( studio, "undo" );
            Check( buffer.Draft == chapter, "Undo did not remove the split and the break together: " + buffer.Draft );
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
                       && second.ClassList.Contains( "lead" ) && second.ClassList.Contains( "quiet" ) && second is { Id: "b", TextContent: "Second text." }
                       && !book.GetDocumentSource( "book.xhtml" ).Contains( "doc-pagebreak", StringComparison.Ordinal ),
                    "The page break was not a CSS break on the selected paragraph: " + book.GetDocumentSource( "book.xhtml" ) );
            }

            Check( studio.Session.HistoryCount == undoDepth + 1 && studio.GlobalStatus.Text == FormattingText.PageBreakInserted, "The page break was not one step: " + studio.GlobalStatus.Text );
            UndoRestoresBook( studio, before, "Undo did not remove the page break" );
        } );

        Test( "Insert anchor names a unique target at the Code caret, refuses an ID the document uses and leaves the draft on cancel",
            () =>
        {
            const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Anchors</title></head><body><p id='first'>Before after.</p></body></html>";
            var studio = OpenRevisionSource( chapter );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", " after", 0 );
            ImmutableHashSet<string> offered = [];
            string? suggestion = null;
            studio.DialogAnswers.Anchor = ( used, suggested ) =>
            {
                offered = used;
                suggestion = suggested;
                return Task.FromResult<string?>( null );
            };
            Execute( studio, "insert-anchor" );
            Check( offered.SetEquals( [ "first" ] ) && suggestion == "anchor-1" && buffer.Draft == chapter, "Cancelling the anchor changed the draft or offered wrong IDs" );

            studio.DialogAnswers.Anchor = ( _, _ ) => Task.FromResult<string?>( "first" );
            Execute( studio, "insert-anchor" );
            Check( buffer.Draft == chapter && studio.GlobalStatus.Text!.Contains( ErrorText.Format( BlockEditingErrors.AnchorIdAlreadyUsed, "first" ) ),
                "A duplicate anchor ID was accepted: " + studio.GlobalStatus.Text );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", " after", 0 );
            studio.DialogAnswers.Anchor = ( _, _ ) => Task.FromResult<string?>( "intro-mark" );
            Execute( studio, "insert-anchor" );
            Check( buffer.Draft.Contains( "<p id='first'>Before<span id=\"intro-mark\"></span> after.</p>", StringComparison.Ordinal ) && studio.GlobalStatus.Text == UiText.Format( RichContentText.AnchorInserted, "intro-mark" ),
                "The anchor was not inserted at the caret: " + buffer.Draft );
            Execute( studio, "undo" );
            Check( buffer.Draft == chapter, "Undo did not remove the anchor" );
        } );

        // Issue #271: auto-increment printed page proposes the label that follows the preceding marker, and the user
        // corrects it or enters a nonnumeric one before the marker is inserted.
        Test( "Auto-increment printed page proposes the label after the preceding marker, lets the user correct it and asks for nonnumeric labels",
            () =>
        {
            const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Pages</title></head><body>"
                + "<p>One <span epub:type='pagebreak' role='doc-pagebreak' id='p1' aria-label='xii'></span>two three.</p><p>Plate <span epub:type='pagebreak' role='doc-pagebreak' id='p2' aria-label='Plate A'></span>after.</p></body></html>";
            var studio = OpenRevisionSource( chapter );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var offered = OfferedPageMarker( studio, " three", "page-auto-increment", _ => null );
            Check( offered is { Existing: false, Label: "xiii" } && buffer.Draft == chapter, "The Roman successor was not proposed or cancelling changed the draft: " + offered );

            offered = OfferedPageMarker( studio, "after", "page-auto-increment", _ => null );
            Check( offered is { Label: "" }, "A nonnumeric label was guessed: " + offered );

            // #643. The module must keep an existing marker even if the preceding page has a numeric successor.
            offered = OfferedPageMarker( studio, "aria-label='Plate A'", "page-auto-increment", _ => null );
            Check( offered is { Existing: true, Label: "Plate A", Id: "p2" } );
            Check( buffer.Draft == chapter );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", " three", 0 );
            studio.DialogAnswers.PageMarker = ( target, _ ) => Task.FromResult<PageMarkerEdit?>( new( "XIV", target.Id ) );
            Execute( studio, "page-auto-increment" );
            Check( buffer.Draft.Contains( "aria-label=\"XIV\"", StringComparison.Ordinal ) && buffer.Draft.Contains( "aria-label='xii'", StringComparison.Ordinal )
                && PageBreakRole().Matches( buffer.Draft ).Count == 3,
                "The corrected marker was not inserted: " + buffer.Draft );
        } );

        Test( "Use PDF page for marker proposes the calibrated label of the current PDF page and refuses missing or ambiguous labels",
            () =>
        {
            var studio = OpenRomanBooks();
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "OCR", 0 );
            Check( studio.SearchCommandsFor( "page-from-pdf" ).Single( match => match.Id == "page-from-pdf" ).DisabledReason == RichContentText.PageFromPdfRequiresScan, "The command was offered without a scan" );
            AnchorRomanPdfPage( studio );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft;
            var offered = OfferedPageMarker( studio, "OCR", "page-from-pdf", target => new( target.Label, target.Id ) );
            Check( offered is { Existing: false, Label: "ii" } && buffer.Draft.Contains( "aria-label=\"ii\"", StringComparison.Ordinal ), "The calibrated label was not proposed and inserted: " + offered );

            CalibrateFirstRomanPageToo( studio );
            var inserted = buffer.Draft;
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "OCR", 0 );
            Execute( studio, "page-from-pdf" );
            Check( buffer.Draft == inserted && studio.GlobalStatus.Text!.Contains( UiText.Format( RichContentText.PdfPageLabelAmbiguous, 2 ) ), "An ambiguous PDF page invented a label: " + studio.GlobalStatus.Text );
            UnmapRomanPdfPages( studio );
            Execute( studio, "page-from-pdf" );
            Check( buffer.Draft == inserted && studio.GlobalStatus.Text!.Contains( UiText.Format( RichContentText.PdfPageHasNoPrintedLabel, 2 ) ), "An unmapped PDF page invented a label: " + studio.GlobalStatus.Text );
            Check( draft != inserted, "The approved marker was not kept" );
        } );

        Test( "Insert section break splits the document into a named spine document after it, keeps note links working and refuses paragraph text",
            () =>
        {
            const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Sections</title></head><body>"
                + "<p id='r'>Text<a id='ref1' href='#n1'>1</a></p><p id='second'>Second part.</p><aside id='n1'><a href='#ref1'>back</a> Note.</aside></body></html>";
            var studio = OpenRevisionSource( chapter );
            var documents = studio.Session.Project.After!.Documents.Select( document => document.Path ).ToArray();
            FileNameRequest? asked = null;
            studio.DialogAnswers.FileName = request =>
            {
                asked = request;
                return Task.FromResult<FileNameChoice?>( null );
            };
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='second'>", 0 );
            Execute( studio, "insert-section-break" );
            Check( asked?.Name == "book-2.xhtml" && studio.Session.Project.After!.Documents.Select( document => document.Path ).SequenceEqual( documents ), "Cancelling the section break changed the spine" );

            studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( "book-part.xhtml", null ) );
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Second", 3 );
            Execute( studio, "insert-section-break" );
            Check( studio.GlobalStatus.Text!.Contains( EpubNavigationErrors.SectionBreaksBelongBetweenTopLevelBlocks ) && !studio.Session.Project.After!.Resources.ContainsKey( "book-part.xhtml" ),
                "A section break inside paragraph text was not refused: " + studio.GlobalStatus.Text );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='second'>", 0 );
            Execute( studio, "insert-section-break" );
            var book = studio.Session.Project.After!;
            var paths = book.Documents.Select( document => document.Path ).ToList();
            Check( paths.IndexOf( "book-part.xhtml" ) == paths.IndexOf( "book.xhtml" ) + 1 && studio.State.ActivePath == "book-part.xhtml"
                && book.GetDocumentSource( "book.xhtml" ).Contains( "href='book-part.xhtml#n1'", StringComparison.Ordinal )
                && book.GetDocumentSource( "book-part.xhtml" ).Contains( "href='book.xhtml#ref1'", StringComparison.Ordinal ),
                "The split did not place the new document or repoint the note links: " + string.Join( ", ", paths ) );
            Execute( studio, "undo" );
            Check( !studio.Session.Project.After!.Resources.ContainsKey( "book-part.xhtml" ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == chapter, "Undo did not restore the single document" );
        } );
    }
}
