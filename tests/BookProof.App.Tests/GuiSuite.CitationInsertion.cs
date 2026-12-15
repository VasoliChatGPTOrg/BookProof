using Vipl.BookProof.App.Dialogs.References;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string CitationInsertSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body><p id='cited'>As shown (<em>Kant</em>, 1790) here.</p></body></html>";
    private const string CitationInsertCaret = " here";

    /// <summary>The insertion source open in the Revision Code editor with the caret before <see cref="CitationInsertCaret"/>.</summary>
    private ( StudioWindow Studio, TextEditor Code, string Original ) OpenCitationInsertion( bool withRecords = true )
    {
        var opened = OpenSourceAt( CitationInsertSource, CitationInsertCaret, 0 );
        if ( withRecords )
        {
            GiveCitationRecords( opened.Studio );
        }

        return opened;
    }

    private static string AddCitationRefusal( StudioWindow studio ) => studio.SearchCommandsFor( "add-citation" ).Single( match => match.Id == "add-citation" ).DisabledReason ?? "";

    /// <summary>Answers the citation dialog with the first record and the given placement, recording the context it was offered.</summary>
    private static Func<CitationInsertionContext?> AnswerCitation( StudioWindow studio, CitationPlacement placement )
    {
        CitationInsertionContext? offered = null;
        studio.DialogAnswers.CitationInsert = context =>
        {
            offered = context;
            return Task.FromResult<CitationInsertChoice?>( new( [ new( context.Records[ 0 ].Key ) ], placement ) );
        };
        return () => offered;
    }

    // Issue #388 (undo restores exact prior markup and citation state): one Undo must remove the citation text and its record together.
    private void UndoCitationAndClose( StudioWindow studio, string original, string message )
    {
        Execute( studio, "undo" );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text == original && studio.Session.Project.Citations.Occurrences.IsEmpty, message );
        studio.CloseTestSession();
    }

    private void CitationInsertionChecks()
    {
        // Issue #388 (native citation dialog uses real selected items with locator; live rendered preview; commit at exact caret;
        // test cancellation; undo restores exact prior markup and citation state): the ribbon command opens the native dialog against
        // the actual Code caret, its preview is what lands in the book, and Cancel or one Undo leave nothing behind.
        Test( "Add citation in Code inserts the previewed citation from the native dialog at the caret, changes nothing on Cancel and undoes in one step",
            () =>
        {
            var ( empty, _, _ ) = OpenCitationInsertion( false );
            Check( AddCitationRefusal( empty ) == ReferenceUiText.ImportABibliographicLibraryFirst, "Add citation was offered without a bibliographic library" );
            empty.CloseTestSession();

            var ( studio, code, original ) = OpenCitationInsertion();
            var caret = code.CaretOffset;
            var history = studio.Session.HistoryCount;
            var ( cancel, cancelling ) = OpenTextDialog<CitationInsertDialog>( studio, "add-citation" );
            InvokeTextDialogButton( cancel, ControlsText.Cancel, cancelling );
            Check( code.Text == original && code.CaretOffset == caret && studio.Session.HistoryCount == history && !studio.Session.Dirty
                && studio.Session.Project.Citations.Occurrences.IsEmpty, "Cancelling the citation dialog changed the source, caret, history or library" );

            var ( dialog, inserting ) = OpenTextDialog<CitationInsertDialog>( studio, "add-citation" );
            var apply = Find<Button>( dialog, "CitationInsertApply" );
            var preview = Find<TextBlock>( dialog, "CitationInsertPreview" );
            Check( !apply.IsEnabled && preview.Text == ReferenceUiText.CitationPreviewEmpty, "An empty citation could be inserted" );
            Find<ComboBox>( dialog, "CitationInsertRecords" ).SelectedIndex = 1;
            ClickNamed( dialog, "CitationInsertAdd" );
            Find<ComboBox>( dialog, "CitationInsertLocatorType" ).SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Check( !apply.IsEnabled, "A locator without a value could be inserted" );
            Find<TextBox>( dialog, "CitationInsertLocatorValue" ).Text = "12";
            Dispatcher.UIThread.RunJobs();
            var rendered = preview.Text;
            Check( rendered == "(Kant, 1793, p. 12)" && apply.IsEnabled, "The preview did not render the chosen edition and page: " + rendered );
            InvokeTextDialogButton( dialog, ReferenceUiText.InsertCitation, inserting );

            // The transaction re-renders the pane, so the caret is read from the Code editor shown now.
            var span = $"<span id=\"bookproof-citation-1\">{rendered}</span>";
            var occurrence = studio.Session.Project.Citations.Occurrences.Single();
            var shown = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( shown.Text == original.Insert( caret, span ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == shown.Text
                && shown.CaretOffset == caret + span.Length && shown.SelectionLength == 0,
                "The citation was not inserted at the Code caret with the caret after it: " + shown.Text );
            Check( occurrence is { Ownership: CitationOwnership.Generated, Anchor.Text: "(Kant, 1793, p. 12)", Anchor.ElementId: "bookproof-citation-1" }
                && occurrence.Items.Single() == new CitationItem( CitationLinkRecords[ 1 ].Key, "page", "12" ) && studio.Session.HistoryCount == history + 1,
                "The inserted citation was not recorded with its edition and locator in one step" );
            UndoCitationAndClose( studio, original, "One Undo did not remove the citation text and record together" );
        } );

        // Issue #388 (preserve selected text unless explicit replacement; actual selection in Code and Design views; same command and
        // transaction): a Design selection keeps its words and stays selected while the citation follows it, and only the explicit
        // replacement choice removes the words.
        Test( "Add citation in Design keeps the selected words and their selection, or replaces them only when the reader chooses to",
            () =>
        {
            var ( studio, _, original ) = OpenCitationInsertion();
            Execute( studio, "view-design" );
            var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            var ( start, end ) = ( original.IndexOf( "shown", StringComparison.Ordinal ), original.IndexOf( "shown", StringComparison.Ordinal ) + "shown".Length );
            const string span = "<span id=\"bookproof-citation-1\">(Kant, 1790)</span>";

            SelectDesignText( studio, "cited", 3, 8 );
            var offered = AnswerCitation( studio, CitationPlacement.AtCaret );
            Execute( studio, "add-citation" );
            Check( offered() is { SelectedText: "shown", ReplaceRefusal: null } && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original.Insert( end, span )
                && view.SelectionStart == start && view.SelectionEnd == end,
                "The Design selection did not keep its words and range with the citation after it: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );

            SelectDesignText( studio, "cited", 3, 8 );
            AnswerCitation( studio, CitationPlacement.ReplaceSelection );
            Execute( studio, "add-citation" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original.Replace( "shown", span, StringComparison.Ordinal )
                && view.SelectionStart == start + span.Length && view.SelectionEnd == view.SelectionStart && !studio.Session.HasDrafts,
                "The explicit replacement did not replace exactly the selected words: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );

        // Issue #388 (read-only Original/PDF refuse; invalid draft preserved; stale caret/source guard; preserve original bytes): the
        // command never targets a read-only pane or an invalid draft, and a dialog answered after the caret moved inserts nothing.
        Test( "Add citation refuses the Original, the PDF and an invalid draft and discards a dialog whose caret moved, keeping the Original bytes",
            () =>
        {
            var ( originalBook, revisionBook ) = ( Sample( "revision.epub" ), Sample( "revision.epub" ) );
            foreach ( var book in new[] { originalBook, revisionBook } )
            {
                Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", CitationInsertSource ) );
            }

            var baseline = Snapshot( originalBook );
            var studio = OpenBooks( originalBook, revisionBook );
            GiveCitationRecords( studio );
            studio.DialogAnswers.CitationInsert = _ => throw new CheckFailedException( "A refused source opened the citation dialog" );
            PlaceCodeCaret( studio, BookSide.Original, "book.xhtml", CitationInsertCaret, 0 );
            Check( AddCitationRefusal( studio ) == UiText.SelectAWritableRevisionXHTMLResourceFirst, "Add citation was offered in the read-only Original" );

            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", CitationInsertCaret, 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "add-citation" );
            Check( AddCitationRefusal( studio ) == UiText.FixTheInvalidSourceDraftBeforeTransformingIt && buffer is { Draft: "<html", Error: not null },
                "An invalid draft was offered the citation or lost" );
            Execute( studio, "undo" );

            code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", CitationInsertCaret, 0 );
            var ( history, unchanged ) = ( studio.Session.HistoryCount, code.Text );
            studio.DialogAnswers.CitationInsert = context =>
            {
                code.CaretOffset = code.Text.IndexOf( "As", StringComparison.Ordinal );
                Dispatcher.UIThread.RunJobs();
                return Task.FromResult<CitationInsertChoice?>( new( [ new( context.Records[ 0 ].Key ) ], CitationPlacement.AtCaret ) );
            };
            Execute( studio, "add-citation" );
            Check( studio.GlobalStatus.Text == ReferenceUiText.CitationInsertionContextChanged && code.Text == unchanged && studio.Session.HistoryCount == history
                && studio.Session.Project.Citations.Occurrences.IsEmpty, "A dialog answered after the caret moved inserted a citation" );
            Check( Preserved( originalBook, baseline ) && studio.Session.Project.Before!.GetDocumentSource( "book.xhtml" ) == CitationInsertSource, "The Original changed" );
            studio.CloseTestSession();

            var demo = PdfFocusedDemo();
            Check( demo.State.PdfFocused && AddCitationRefusal( demo ) == UiText.SelectAWritableRevisionXHTMLResourceFirst, "Add citation was offered in the read-only PDF" );
            demo.CloseTestSession();
        } );

        // Issue #388 (V17: Add Citation works against the actual editable document and exact selection in Edit and References with the
        // same command and transaction; preserve caret, draft, undo and scope across workspace transitions): the References workspace
        // must insert at the caret the Edit workspace left, and returning to Edit must show the same citation and undo it in one step.
        Test( "Add citation in the References workspace inserts at the caret kept from Edit, and Edit shows and undoes the same citation",
            () =>
        {
            var ( studio, code, original ) = OpenCitationInsertion();
            var ( caret, history ) = ( code.CaretOffset, studio.Session.HistoryCount );
            const string span = "<span id=\"bookproof-citation-1\">(Kant, 1790)</span>";
            Execute( studio, "workspace-references" );
            // The References workspace shows the Revision in Design; the caret the Code editor left is its insertion point there.
            var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.References && view is { Editor: EditorView.Design } && view.SelectionStart == caret &&
                   view.SelectionEnd == caret && AddCitationRefusal( studio ) == "",
                $"The References workspace did not keep the caret or offer Add citation: {view.Editor} {view.SelectionStart} / {AddCitationRefusal( studio )}" );

            var offered = AnswerCitation( studio, CitationPlacement.AtCaret );
            Execute( studio, "add-citation" );
            Check( offered() is { SelectedText: "" } && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original.Insert( caret, span ) &&
                   studio.Session.HistoryCount == history + 1,
                "Add citation in References did not insert at the kept caret in one step: " + studio.GlobalStatus.Text );

            Execute( studio, "workspace-edit" );
            var edit = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( edit.Text == original.Insert( caret, span ) && edit.CaretOffset == caret + span.Length, "Edit did not show the citation added in References with the caret after it" );
            UndoCitationAndClose( studio, original, "Undo in Edit did not remove the citation added in References" );
        } );

        // Issue #388 (render Add citation with the saved project citation style and locale from #392; live rendered preview; the
        // inserted text is what Refresh #394 renders; native StudioWindow event tests): after Citation style saves the Serbian Cyrillic
        // locale, the native Add citation dialog must preview and insert in that locale, and the Refresh citations dialog opened right
        // after must report the book up to date.
        Test( "Add citation previews and inserts in the project locale saved by Citation style, and Refresh citations then finds nothing to change",
            () =>
        {
            var ( studio, code, original ) = OpenCitationInsertion();
            var caret = code.CaretOffset;
            var ( style, choosing ) = OpenTextDialog<CitationStyleDialog>( studio, "citation-style" );
            SelectCitationLocale( style, ReferenceUiText.CitationLocaleSerbianCyrillic );
            InvokeTextDialogButton( style, ReferenceUiText.CitationStyleUse, choosing );
            Check( studio.Session.Project.Citations is { Style: CitationStyleCatalog.DefaultId, StyleLocale: "sr-Cyrl-RS" }, "Citation style did not save the Serbian Cyrillic locale" );

            var ( dialog, inserting ) = OpenTextDialog<CitationInsertDialog>( studio, "add-citation" );
            Find<ComboBox>( dialog, "CitationInsertRecords" ).SelectedIndex = 1;
            ClickNamed( dialog, "CitationInsertAdd" );
            Find<ComboBox>( dialog, "CitationInsertLocatorType" ).SelectedIndex = 1;
            Find<TextBox>( dialog, "CitationInsertLocatorValue" ).Text = "12";
            Dispatcher.UIThread.RunJobs();
            var rendered = Find<TextBlock>( dialog, "CitationInsertPreview" ).Text;
            Check( rendered == "(Kant, 1793, стр. 12)", "The preview did not render in the saved project locale: " + rendered );
            InvokeTextDialogButton( dialog, ReferenceUiText.InsertCitation, inserting );
            var shown = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( shown.Text == original.Insert( caret, $"<span id=\"bookproof-citation-1\">{rendered}</span>" ) &&
                   studio.Session.Project.Citations.Occurrences.Single().Anchor.Text == rendered,
                "The inserted citation is not the previewed text: " + shown.Text );

            var history = studio.Session.HistoryCount;
            var ( refresh, closing ) = OpenTextDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            Check( DialogText( refresh, "CitationRefreshSummary" ) == ReferenceUiText.RefreshCitationsUpToDate && !Find<Button>( refresh, "CitationRefreshApply" ).IsEnabled &&
                   RefreshChangeTexts( refresh ).Length == 0,
                "Refresh citations offered to rewrite the citation just added: " + string.Join( " | ", RefreshChangeTexts( refresh ) ) );
            InvokeTextDialogButton( refresh, ControlsText.Cancel, closing );
            Check( studio.Session.HistoryCount == history && shown.Text == studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ), "Closing the refresh preview changed the book" );
            studio.CloseTestSession();
        } );
    }

    // Issue #388 (read-only Original/PDF refuse), shared with #394: the startup demo in three-way mode with the read-only PDF focused
    // by a click on its zoom control, so a command's refusal there is checked through the real focus.
    private StudioWindow PdfFocusedDemo()
    {
        var demo = StartupDemo();
        Execute( demo, "three-way" );
        demo.UpdateLayout();
        var zoom = demo.Commands[ "pdf-zoom-in" ].OfType<Button>().Single();
        ClickAt( demo, zoom.TranslatePoint( new Point( 10, 10 ), demo )!.Value );
        return demo;
    }

    // Issue #388 (native citation dialog; live rendered preview; localize UI): the composed dialog is rendered in each application
    // theme so its fields, placement choice and preview can be inspected and approved by a person.
    private void CaptureCitationInsertion() => Test( "The Add citation dialog renders a composed cluster with its placement choice and preview in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Citation dialog captures need a capture report." );
        var ( studio, code, _ ) = OpenCitationInsertion();
        ResizeStudio( studio, 1440 );
        code.Select( code.Text.IndexOf( "shown", StringComparison.Ordinal ), "shown".Length );
        Dispatcher.UIThread.RunJobs();
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( dialog, inserting ) = OpenTextDialog<CitationInsertDialog>( studio, "add-citation" );
            foreach ( var record in new[] { 1, 0 } )
            {
                Find<ComboBox>( dialog, "CitationInsertRecords" ).SelectedIndex = record;
                ClickNamed( dialog, "CitationInsertAdd" );
            }

            Find<ListBox>( dialog, "CitationInsertItems" ).SelectedIndex = 0;
            Find<ComboBox>( dialog, "CitationInsertLocatorType" ).SelectedIndex = 1;
            Find<TextBox>( dialog, "CitationInsertLocatorValue" ).Text = "12";
            CaptureAndCancel( report, dialog, inserting, "citation-insert-" + theme, theme );
        }

        studio.CloseTestSession();
    } );
}
