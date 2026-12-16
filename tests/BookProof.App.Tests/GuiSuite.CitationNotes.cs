using Vipl.BookProof.EpubNavigation;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

// #659 and #684. Inspect inserted citations through the shared EPUB note reader.
internal sealed partial class GuiSuite
{
    private const string ChicagoNotesStyleId = "http://www.zotero.org/styles/chicago-notes-bibliography";

    /// <summary>The note reference Add citation writes in a note style, linked to its footnote.</summary>
    private static string CitationNoteReference( int number, string label ) =>
        $"<a xmlns:epub=\"http://www.idpf.org/2007/ops\" id=\"bookproof-ref-{number}\" href=\"#bookproof-note-{number}\" epub:type=\"noteref\" role=\"doc-noteref\">{label}</a>";

    /// <summary>The start of the footnote that holds the generated citation's element.</summary>
    private static string CitationFootnoteStart( int number, int citation ) =>
        $"<aside xmlns:epub=\"http://www.idpf.org/2007/ops\" id=\"bookproof-note-{number}\" epub:type=\"footnote\" role=\"doc-footnote\"><p><span id=\"bookproof-citation-{citation}\">";

    /// <summary>The citation insertion source with Chicago notes as the saved project style.</summary>
    private ( StudioWindow Studio, TextEditor Code, string Original ) OpenNoteCitationInsertion()
    {
        var opened = OpenCitationInsertion();
        var library = opened.Studio.Session.Project.Citations;
        opened.Studio.Session.ChangeCitations( library,
            CitationStyleCatalog.Choose( library, new( CitationStyleCatalog.Bundled.Single( style => style.Id == ChicagoNotesStyleId ), null ) ) );
        opened.Studio.Session.MarkSaved();
        return opened;
    }

    /// <summary>Adds a citation of the first record through the native dialog at the Code caret and returns its preview, the text and its findings.</summary>
    private static string AddFirstRecordThroughDialog( StudioWindow studio )
    {
        var ( dialog, inserting ) = OpenViewDialog<CitationInsertDialog>( studio, "add-citation" );
        Find<ComboBox>( dialog, "CitationInsertRecords" ).SelectedIndex = 0;
        ClickNamed( dialog, "CitationInsertAdd" );
        Dispatcher.UIThread.RunJobs();
        var rendered = Find<TextBlock>( dialog, "CitationInsertPreview" ).Text ?? "";
        InvokeTextDialogButton( dialog, ReferenceUiText.InsertCitation, inserting );
        return rendered;
    }

    private static string RevisionCode( StudioWindow studio ) => studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text;

    /// <summary>Opens the refresh preview, checks it lists exactly what Refresh plans now, and applies it or cancels when nothing changes.</summary>
    private static CitationRefreshPlan RefreshThroughDialog( StudioWindow studio )
    {
        var expected = CitationRefresh.Prepare( studio.Session.Project.Citations, studio.Session.Project.After! );
        var ( dialog, closing ) = OpenViewDialog<CitationRefreshDialog>( studio, "refresh-citations" );
        Check( RefreshChangeTexts( dialog ).SequenceEqual( expected.Changes.Select( CitationRefreshDialog.ChangeText ) ) &&
            Find<Button>( dialog, "CitationRefreshApply" ).IsEnabled == !expected.Changes.IsEmpty &&
            DialogText( dialog, "CitationRefreshKept" ) == ( expected.Kept.IsEmpty ? ReferenceUiText.RefreshCitationsNothingKept
                : string.Join( Environment.NewLine, expected.Kept.Select( entry => "• " + CitationRefreshDialog.KeptText( entry ) ) ) ),
            "The refresh preview did not list the planned changes and what it keeps: " + string.Join( " | ", RefreshChangeTexts( dialog ) ) );
        InvokeTextDialogButton( dialog, expected.Changes.IsEmpty ? ControlsText.Cancel : ReferenceUiText.RefreshCitationsApply, closing );
        return expected;
    }

    private void CitationNoteChecks()
    {
        // Issue #394 (Opus checkpoint remainder: move note-style citations into footnotes; numbering changes; idempotence; undo; native
        // StudioWindow event tests) with #388 (footnote citations; commit at exact caret; undo restores exact prior markup): in Chicago
        // notes the native Add citation dialog must write a footnote linked from the caret, Refresh must leave it alone right after and,
        // after another add, renumber it and render its position: Chicago 18 gives a repeated work its short form where earlier styles
        // wrote ibid (the ibid form itself is specified in CoreSuite.CitationNotes). Each command must undo in one step.
        Test( "Add citation in Chicago notes writes a linked footnote from the native dialog, and Refresh after another add renumbers it in its subsequent form",
            () =>
        {
            var ( studio, code, original ) = OpenNoteCitationInsertion();
            var ( caret, history ) = ( code.CaretOffset, studio.Session.HistoryCount );
            var rendered = AddFirstRecordThroughDialog( studio );

            var reference = CitationNoteReference( 1, "1" );
            var written = RevisionCode( studio );
            var body = original.IndexOf( "</body>", StringComparison.Ordinal );
            Check( written.StartsWith( original.Insert( caret, reference )[ .. ( body + reference.Length ) ] + CitationFootnoteStart( 1, 1 ), StringComparison.Ordinal ) &&
                written.EndsWith( "</aside></body></html>", StringComparison.Ordinal ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == written &&
                studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == caret + reference.Length && studio.Session.HistoryCount == history + 1,
                "The citation was not written as a footnote linked from the caret in one step: " + written );
            var note = BookNotes.Read( studio.Session.Project.After! ).Single();
            Check( note is { Kind: NoteKind.Footnote, Label: "1", ReferenceId: "bookproof-ref-1", NoteId: "bookproof-note-1", Problem: NoteProblem.None } &&
                studio.Session.Project.Citations.Occurrences.Single().Anchor is { ElementId: "bookproof-citation-1" } anchor && rendered.StartsWith( anchor.Text, StringComparison.Ordinal ),
                "The footnote is not linked from its reference or does not hold the previewed citation: " + note );
            Check( RefreshThroughDialog( studio ).Changes.IsEmpty && RevisionCode( studio ) == written, "A refresh right after the add offered changes" );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "As shown", 0 );
            AnswerCitation( studio, CitationPlacement.AtCaret );
            Execute( studio, "add-citation" );
            var added = RevisionCode( studio );
            Check( added.Contains( CitationNoteReference( 2, "1" ) + "As shown", StringComparison.Ordinal ) &&
                added.IndexOf( CitationFootnoteStart( 2, 2 ), StringComparison.Ordinal ) < added.IndexOf( CitationFootnoteStart( 1, 1 ), StringComparison.Ordinal ),
                "The earlier citation's footnote was not placed before the later one: " + added );

            var plan = RefreshThroughDialog( studio );
            var refreshed = RevisionCode( studio );
            Check( plan.Changes.Length == 2 && plan.Changes[ 0 ] is { Target: CitationRefreshTarget.Citation, ElementId: "bookproof-citation-1", Position: 2 } &&
                plan.Changes[ 0 ].After == "Kant, “Kritik Der Urteilskraft.”" &&
                plan.Changes[ 1 ] is { Target: CitationRefreshTarget.NoteNumber, ElementId: "bookproof-citation-1", Before: "1", After: "2" } &&
                refreshed.Contains( "1790)" + CitationNoteReference( 1, "2" ), StringComparison.Ordinal ) &&
                refreshed.Contains( CitationFootnoteStart( 1, 1 ) + plan.Changes[ 0 ].After + "</span>", StringComparison.Ordinal ) &&
                studio.Session.HistoryCount == history + 3 && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.RefreshCitationsApplied, 2, 1 ),
                "The refresh did not renumber the later note and give it the subsequent short form: " + refreshed );
            Check( RefreshThroughDialog( studio ).Changes.IsEmpty, "A refreshed book offered another refresh" );

            Execute( studio, "undo" );
            Check( RevisionCode( studio ) == added, "Undo did not restore the notes as they were before the refresh" );
            Execute( studio, "undo" );
            Execute( studio, "undo" );
            Check( RevisionCode( studio ) == original && studio.Session.Project.Citations.Occurrences.IsEmpty, "Undo did not remove each footnote, reference and citation" );
            studio.CloseTestSession();
        } );

        // Issue #394 (preserve manual literal text and warn on manual edits instead of silently overwriting; numbering changes; native
        // StudioWindow event tests): a footnote edited in the Code editor stays as written and is reported in the refresh preview, while
        // its reference still takes its number after another add.
        Test( "Refresh keeps a citation footnote edited in Code, reports it and still renumbers its reference",
            () =>
        {
            var ( studio, _, _ ) = OpenNoteCitationInsertion();
            AddFirstRecordThroughDialog( studio );
            var shown = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var end = shown.Text.IndexOf( "</span></p>", StringComparison.Ordinal );
            shown.Text = shown.Text.Insert( end, " (my note)" );
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "apply-drafts" );

            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "As shown", 0 );
            AnswerCitation( studio, CitationPlacement.AtCaret );
            Execute( studio, "add-citation" );
            var plan = RefreshThroughDialog( studio );
            var refreshed = RevisionCode( studio );
            Check( plan.Changes.Single() is { Target: CitationRefreshTarget.NoteNumber, ElementId: "bookproof-citation-1", Before: "1", After: "2" } &&
                plan.Kept.Single() is { Reason: CitationRefreshKeptReason.ManualEdit, ElementId: "bookproof-citation-1" } kept && kept.Text.EndsWith( " (my note)", StringComparison.Ordinal ) &&
                refreshed.Contains( " (my note)</span></p>", StringComparison.Ordinal ) && refreshed.Contains( CitationNoteReference( 1, "2" ), StringComparison.Ordinal ),
                "The edited footnote was rewritten or not reported, or its reference kept the old number: " + refreshed );
            studio.CloseTestSession();
        } );
    }
}
