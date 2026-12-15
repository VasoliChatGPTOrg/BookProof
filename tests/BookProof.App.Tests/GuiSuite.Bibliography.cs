using System.Xml.Linq;
using Vipl.BookProof.App.Dialogs.References;
using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string ApaStyleId = "http://www.zotero.org/styles/apa";

    /// <summary>The citation book with the APA style chosen, its draft discarded and the Original side holding the untouched sample.</summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> OriginalBytes ) OpenBibliographyBook( bool chooseStyle = true )
    {
        var ( studio, draft ) = OpenCitationStyleBook();
        draft.Discard();
        var original = NavigationBook();
        var originalBytes = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        if ( chooseStyle )
        {
            var library = studio.Session.Project.Citations;
            studio.Session.ChangeCitations( library, CitationStyleCatalog.Choose( library, new( CitationStyleCatalog.Bundled.Single( style => style.Id == ApaStyleId ), null ) ) );
        }
        studio.Session.MarkSaved();
        return ( studio, original, originalBytes );
    }

    /// <summary>
    /// The styled bibliography book with what a References command must leave unchanged until it commits: the revision's bytes, the
    /// citation library and the history count.
    /// </summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> OriginalBytes, Dictionary<string, byte[]> Revision, CitationLibrary Library, int History )
        OpenBibliographyBaseline()
    {
        var ( studio, original, originalBytes ) = OpenBibliographyBook();
        return ( studio, original, originalBytes, Snapshot( studio.Session.Project.After! ), studio.Session.Project.Citations, studio.Session.HistoryCount );
    }

    private static string? BibliographyRefusal( StudioWindow studio ) =>
        studio.SearchCommandsFor( UiText.RibbonBibliography ).Single( match => match.Id == "insert-bibliography" ).DisabledReason;

    private void BibliographyChecks()
    {
        // Issue #393 (native command and dialog; insert at caret as one undoable transaction in an editable revision document; cancel
        // and a stale caret leave the draft; read-only Original refused; original EPUB bytes unchanged; repeated generation refused):
        // the References command must insert the APA bibliography of the cited records at the Code caret as one draft Undo step.
        Test( "Insert bibliography previews the cited records in the project style and inserts them at the Code caret as one Undo step, refusing Original and stale carets",
            () =>
        {
            var ( unstyled, _, _ ) = OpenBibliographyBook( chooseStyle: false );
            PlaceCodeCaret( unstyled, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            // A project without a style setting lists its cited records in the bundled default style that Add citation (#388) uses.
            var ( unstyledPreview, closing ) = OpenTextDialog<BibliographyDialog>( unstyled, "insert-bibliography" );
            Check( BibliographyRefusal( unstyled ) is null && DialogText( unstyledPreview, "BibliographyEntries" ).Split( Environment.NewLine ).Length == 2,
                "The default style did not list the two cited editions: " + DialogText( unstyledPreview, "BibliographyEntries" ) );
            InvokeTextDialogButton( unstyledPreview, ControlsText.Cancel, closing );
            unstyled.CloseTestSession();

            var ( studio, original, originalBytes, revision, library, history ) = OpenBibliographyBaseline();
            PlaceCodeCaret( studio, BookSide.Original, "book.xhtml", "<body>", 0 );
            Check( BibliographyRefusal( studio ) == UiText.SelectAWritableRevisionXHTMLResourceFirst, "The bibliography was offered in the read-only Original" );

            // Issue #393: navigation is editable but outside the reading order that refresh and print consume.
            PlaceCodeCaret( studio, BookSide.Revision, "nav.xhtml", "<body>", 0 );
            Check( BibliographyRefusal( studio ) == ReferenceUiText.BibliographyNeedsReadingOrder &&
                   Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history,
                "Bibliography insertion was available in the auxiliary navigation document or changed the book" );

            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var before = buffer.Draft;
            var ( preview, cancelling ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            var entries = DialogText( preview, "BibliographyEntries" ).Split( Environment.NewLine );
            Check( entries.Length == 2 && entries.All( entry => entry.StartsWith( "Kant, I. (", StringComparison.Ordinal ) ) &&
                Find<TextBox>( preview, "BibliographyHeading" ).Text == ReferenceUiText.BibliographyDefaultHeading &&
                DialogText( preview, "BibliographySummary" ) == UiText.Format( ReferenceUiText.BibliographySummary, 2, 2 ),
                "The dialog did not preview the two cited editions in APA: " + string.Join( " | ", entries ) );
            // Issue #393 (valid XHTML): a bad heading disables confirmation and gives the reason while the preview stays open.
            Find<TextBox>( preview, "BibliographyHeading" ).Text = "Sources\u0001";
            Dispatcher.UIThread.RunJobs();
            Check( !Find<Button>( preview, "BibliographyInsert" ).IsEnabled &&
                DialogText( preview, "BibliographySummary" ) == CoreErrorText.BibliographyHeadingInvalidCharacters );
            InvokeTextDialogButton( preview, ControlsText.Cancel, cancelling );
            Check( buffer.Draft == before && studio.Session.HistoryCount == history && !studio.Session.Dirty, "Cancelling changed the draft or the project" );

            var ( stale, moving ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            code.CaretOffset = code.Text.IndexOf( "<p id='c1'>", StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            InvokeTextDialogButton( stale, ReferenceUiText.BibliographyInsert, moving );
            Check( buffer.Draft == before && studio.GlobalStatus.Text == ReferenceUiText.BibliographyContextChanged, "A moved caret did not stop the insertion: " + studio.GlobalStatus.Text );

            code.CaretOffset = code.Text.IndexOf( "<p id='c2'>", StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            var ( dialog, inserting ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            Find<TextBox>( dialog, "BibliographyHeading" ).Text = "  Literatura  ";
            InvokeTextDialogButton( dialog, ReferenceUiText.BibliographyInsert, inserting );
            var section = buffer.Draft.IndexOf( "<section id=\"bibliography\"", StringComparison.Ordinal );
            Check( section > before.IndexOf( "<p id='c1'>", StringComparison.Ordinal ) && section < buffer.Draft.IndexOf( "<p id='c2'>", StringComparison.Ordinal ) &&
                buffer.Draft.Contains( "<h2>Literatura</h2>", StringComparison.Ordinal ) && buffer.Draft.Contains( "role=\"doc-bibliography\"", StringComparison.Ordinal ) &&
                studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.BibliographyInserted, 2 ),
                "The bibliography was not inserted at the caret: " + studio.GlobalStatus.Text );
            Check( Preserved( studio.Session.Project.After!, revision ) && Preserved( original, originalBytes ) && ReferenceEquals( studio.Session.Project.Citations, library ),
                "Inserting the bibliography changed a committed book or the citation library" );

            var inserted = buffer.Draft;
            var ( again, repeating ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            InvokeTextDialogButton( again, ReferenceUiText.BibliographyInsert, repeating );
            Check( buffer.Draft == inserted && studio.GlobalStatus.Text!.Contains( CoreErrorText.BibliographyAlreadyInDocument, StringComparison.Ordinal ),
                "A second bibliography was inserted in the document: " + studio.GlobalStatus.Text );

            // Issue #393 (repeat generation): a pending bibliography prevents creating another one in a different chapter.
            PlaceCodeCaret( studio, BookSide.Revision, "second.xhtml", "<p id='target-paragraph'>", 0 );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var otherText = other.Draft;
            var repeated = studio.ExecuteAsync( "insert-bibliography" );
            WaitForUi( () => repeated.IsCompleted || studio.OwnedWindows.OfType<BibliographyDialog>().Any() );
            if ( studio.OwnedWindows.OfType<BibliographyDialog>().SingleOrDefault() is { } duplicate )
            {
                InvokeTextDialogButton( duplicate, ControlsText.Cancel, repeated );
            }
            Pump( repeated );
            Check( studio.GlobalStatus.Text == CoreErrorText.Format( CoreErrorText.BibliographyAlreadyGenerated, "book.xhtml" ) &&
                   buffer.Draft == inserted && other.Draft == otherText && Preserved( studio.Session.Project.After!, revision ),
                "The bibliography in the other draft did not prevent a duplicate preview, or the check changed a source" );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            Execute( studio, "undo" );
            Check( buffer.Draft == before, "Undo did not remove the bibliography in one step" );
            studio.CloseTestSession();
        } );

        // #393, #659: a citation deleted in another open chapter must disappear from both the preview and
        // the bibliography inserted at the Code caret. Undo affects only the insertion in the target chapter.
        Test( "Caret bibliography respects a draft removing the only citation of an edition in another chapter",
            CaretBibliographyWithChapterDraft );

        // Issue #393 (native insertion at the actual caret, before the next block, with one Undo): the Design
        // editor uses document positions for the same References command and keeps the neighboring citations.
        Test( "Insert bibliography from Design keeps the surrounding paragraphs and undoes in one step",
            () =>
        {
            var ( studio, original, originalBytes ) = OpenBibliographyBook();
            var project = studio.Session.Project;
            var revisionBytes = Snapshot( project.After! );
            var library = project.Citations;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var before = buffer.Draft;

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            Execute( studio, "view-design" );
            SelectDesignText( studio, "c2", 0, 0 );
            var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            var ( dialog, inserting ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            // A viewport reading can arrive while the dialog has focus. It must not replace the retained caret.
            Check( view.Selection?.Active.ElementId == "c2", "The dialog did not retain the Design caret" );
            view.Position = new( BookSide.Revision, "book.xhtml", "c1" );
            InvokeTextDialogButton( dialog, ReferenceUiText.BibliographyInsert, inserting );
            Check( buffer.Draft != before, "The Design caret did not produce a bibliography draft: " + studio.GlobalStatus.Text );

            var body = XDocument.Parse( buffer.Draft ).Descendants( XName.Get( HtmlTags.Body, XmlNamespaces.Xhtml ) ).Single();
            var children = body.Elements().ToArray();
            Check( children.Select( element => ( string? ) element.Attribute( MarkupAttributes.Id ) ).SequenceEqual( [ "c1", "bibliography", "c2" ] ),
                "The bibliography did not land between the two Design paragraphs" );
            Check( children[ 0 ].Value == "As shown (Kant, 1790) here." && children[ 2 ].Value == "Later (Kant, 1793).",
                "Bibliography insertion changed the text surrounding the Design caret" );
            var resultingProject = studio.Session.Project;
            Check( Preserved( resultingProject.After!, revisionBytes ) && Preserved( original, originalBytes ) && ReferenceEquals( resultingProject.Citations, library ),
                "The Design draft changed the committed books or citation library" );

            Execute( studio, "undo" );
            Check( buffer.Draft == before && !studio.Session.HasDrafts, "One Undo did not restore the original Design source" );
            studio.CloseTestSession();
        } );
    }

    private void CaretBibliographyWithChapterDraft()
    {
        var ( studio, _, _, revision, library, history ) = OpenBibliographyBaseline();
        PlaceCodeCaret( studio, BookSide.Revision, "second.xhtml", "<p id='target-paragraph'>", 0 );
        var session = studio.Session;
        var chapter = session.Open( BookSide.Revision, "book.xhtml" );
        var edited = chapter.Draft.Replace( "(Kant, 1793)", "…", StringComparison.Ordinal );
        session.UpdateDraft( chapter, edited );
        var target = session.Open( BookSide.Revision, "second.xhtml" );
        var before = target.Draft;

        var ( dialog, inserting ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
        var entries = DialogText( dialog, "BibliographyEntries" );
        InvokeTextDialogButton( dialog, ReferenceUiText.BibliographyInsert, inserting );
        Check( entries.Contains( "1790", StringComparison.Ordinal ) && !entries.Contains( "1793", StringComparison.Ordinal ),
            "The caret preview retained the deleted citation: " + entries );
        Check( target.Draft.Contains( "1790", StringComparison.Ordinal ) && !target.Draft.Contains( "1793", StringComparison.Ordinal ),
            "The inserted entries differed from the cited editions in the drafts" );

        Execute( studio, "undo" );
        Check( target.Draft == before && chapter.Modified && chapter.Draft == edited && session.HistoryCount == history &&
               ReferenceEquals( session.Project.Citations, library ) && Preserved( session.Project.After!, revision ),
            "Undo changed the earlier chapter edit, the library or the committed book" );
        studio.CloseTestSession();
    }

    // Issue #393 (native command and dialog): the bibliography dialog with its heading, the cited entries and the processor's
    // findings, in each application theme, so a person can review its layout.
    private void CaptureBibliography() => Test( "The bibliography dialog with its heading, cited entries and findings renders in each application theme",
        () =>
    {
        var ( studio, _, _ ) = OpenBibliographyBook();
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
        CaptureDialogInEachTheme<BibliographyDialog>( studio, "insert-bibliography", "bibliography",
            dialog => Check( DialogText( dialog, "BibliographyEntries" ).Length > 0, "The capture's entries are empty" ) );
    } );
}
