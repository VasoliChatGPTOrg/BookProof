using Vipl.BookProof.References.Localization;
using Vipl.BookProof.Projects.Localization;
using Avalonia.Automation;
using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string IeeeStyleId = "http://www.zotero.org/styles/ieee";

    private const string RefreshBookSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body>" +
        "<p id='c1'>As shown (Kant, 1790) here.</p><p id='c2'>Later <span id='bookproof-citation-1'>(Kant, 1793)</span> again.</p></body></html>";

    /// <summary>
    /// A revision with a linked citation of the 1790 edition and a citation Add citation generated for the 1793 edition in APA, whose
    /// project style is now IEEE, saved, with the untouched sample as the Original.
    /// </summary>
    private ( StudioWindow Studio, Book Original, Dictionary<string, byte[]> OriginalBytes ) OpenRefreshBook()
    {
        BibliographicItem[] records = [ .. CitationLinkRecords.Select( record => record with
        {
            Metadata = record.Metadata with
            {
                Type = "book"
            }
        } ) ];
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", RefreshBookSource ) );
        var studio = OpenRevision( book );
        var original = NavigationBook();
        var originalBytes = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        CitationLibrary library = new()
        {
            Items = [ .. records ],
            Occurrences =
            [
                new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( "book.xhtml", "c1", "(Kant, 1790)", 9 ), [ new( records[ 0 ].Key ) ] ),
                new( Guid.NewGuid(), CitationOwnership.Generated, new( "book.xhtml", "bookproof-citation-1", "(Kant, 1793)" ), [ new( records[ 1 ].Key ) ] )
            ]
        };
        studio.Session.ChangeCitations( studio.Session.Project.Citations,
            CitationStyleCatalog.Choose( library, new( CitationStyleCatalog.Bundled.Single( style => style.Id == IeeeStyleId ), null ) ) );
        studio.Session.MarkSaved();
        return ( studio, original, originalBytes );
    }

    private static string? RefreshRefusal( StudioWindow studio ) =>
        studio.SearchCommandsFor( UiText.RefreshCitationsTitle ).Single( match => match.Id == "refresh-citations" ).DisabledReason;

    private static string[] RefreshChangeTexts( Window dialog ) =>
        [ .. Find<ListBox>( dialog, "CitationRefreshChanges" ).Items.OfType<ListBoxItem>().Select( item => AutomationProperties.GetName( item ) ?? "" ) ];

    private void CitationRefreshChecks()
    {
        // Issue #394 (one refresh command with a stable ID and eligibility; precise before/after list with stable anchors; preserve
        // linked-existing literal text; preview/cancel leave dirty/history unchanged; commit only after confirmation as one atomic undoable
        // transaction; read-only sources refused; original bytes unchanged; native StudioWindow event tests): the References command
        // must preview the generated citation the new style renumbers, keep linked text, apply once and undo in one step.
        Test( "Refresh citations previews the generated citation the project style changes, applies it as one Undo step and refuses the Original and the PDF",
            () =>
        {
            var ( studio, original, originalBytes ) = OpenRefreshBook();
            var ( library, history ) = ( studio.Session.Project.Citations, studio.Session.HistoryCount );
            var expected = CitationRefresh.Prepare( library, studio.Session.Project.After! );
            Check( expected.Changes.Single() is { Target: CitationRefreshTarget.Citation, Position: 2, ElementId: "bookproof-citation-1", Before: "(Kant, 1793)", After: "[2]" } &&
                expected.Kept.Single() is { Reason: CitationRefreshKeptReason.LinkedText, Text: "(Kant, 1790)", Rendered: "[1]" },
                "The fixture's refresh is not the IEEE renumbering of the generated citation" );

            PlaceCodeCaret( studio, BookSide.Original, "book.xhtml", "<body>", 0 );
            Check( RefreshRefusal( studio ) == ReferenceUiText.RefreshCitationsRevisionOnly, "Refresh was offered from the read-only Original" );
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "As shown", 3 );
            var caret = code.CaretOffset;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var before = buffer.Draft;
            Check( RefreshRefusal( studio ) is null, "Refresh was not offered in the Revision: " + RefreshRefusal( studio ) );

            var ( preview, cancelling ) = OpenViewDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            Check( RefreshChangeTexts( preview ).SequenceEqual( [ CitationRefreshDialog.ChangeText( expected.Changes[ 0 ] ) ] ) &&
                DialogText( preview, "CitationRefreshSummary" ) == UiText.Format( ReferenceUiText.RefreshCitationsSummary, 1, 1 ) &&
                DialogText( preview, "CitationRefreshKept" ) == "• " + CitationRefreshDialog.KeptText( expected.Kept[ 0 ] ) &&
                Find<Button>( preview, "CitationRefreshApply" ).IsEnabled,
                "The dialog did not preview the change with its location and the linked text it keeps: " + string.Join( " | ", RefreshChangeTexts( preview ) ) );
            InvokeTextDialogButton( preview, ControlsText.Cancel, cancelling );
            Check( buffer.Draft == before && studio.Session.HistoryCount == history && !studio.Session.Dirty && ReferenceEquals( studio.Session.Project.Citations, library ),
                "Cancelling the refresh changed the book, the library or the history" );

            var ( dialog, applying ) = OpenViewDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            InvokeTextDialogButton( dialog, ReferenceUiText.RefreshCitationsApply, applying );
            Check( buffer.Draft == before.Replace( ">(Kant, 1793)</span>", ">[2]</span>", StringComparison.Ordinal ) && code.Text == buffer.Draft && code.CaretOffset == caret &&
                studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.RefreshCitationsApplied, 1, 1 ) && studio.Session.HistoryCount == history + 1,
                "The refresh did not rewrite the generated citation as one step and keep the caret: " + studio.GlobalStatus.Text );
            Check( studio.Session.Project.Citations.Occurrences[ 1 ].Anchor.Text == "[2]" && studio.Session.Project.Citations.Occurrences[ 0 ] == library.Occurrences[ 0 ] &&
                studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "As shown (Kant, 1790) here.", StringComparison.Ordinal ) &&
                Preserved( original, originalBytes ),
                "The refresh changed the linked text, the original or did not record the new text" );

            var ( current, closing ) = OpenViewDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            Check( DialogText( current, "CitationRefreshSummary" ) == ReferenceUiText.RefreshCitationsUpToDate && !Find<Button>( current, "CitationRefreshApply" ).IsEnabled &&
                RefreshChangeTexts( current ).Length == 0, "A refreshed book offered another refresh" );
            InvokeTextDialogButton( current, ControlsText.Cancel, closing );
            Execute( studio, "undo" );
            Check( buffer.Draft == before && studio.Session.Project.Citations.HasSameContent( library ), "Undo did not restore the citation and the library in one step" );
            studio.CloseTestSession();

            var demo = PdfFocusedDemo();
            Check( demo.State.PdfFocused && RefreshRefusal( demo ) == ReferenceUiText.RefreshCitationsRevisionOnly, "Refresh was offered from the read-only PDF" );
            demo.CloseTestSession();
        } );

        // #659 and #394: changing the active source after preview must not apply a stale write from the read-only side.
        Test( "Refresh citations rechecks the active source when the preview is confirmed",
            () =>
        {
            var ( studio, original, bytes ) = OpenRefreshBook();
            const string path = "book.xhtml";
            var session = studio.Session;
            var readOnly = session.Open( BookSide.Original, path );
            var source = session.Open( BookSide.Revision, path );
            PlaceCodeCaret( studio, BookSide.Revision, path, "As shown", 1 );
            var version = session.ChangeVersion;
            var history = session.HistoryCount;
            var before = source.Draft;
            var ( dialog, editing ) = OpenViewDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            studio.ActivateBookSource( BookSide.Original, path );
            Check( readOnly.ReadOnly && studio.State.ActiveSide == BookSide.Original );
            InvokeTextDialogButton( dialog, ReferenceUiText.RefreshCitationsApply, editing );
            Check( session.ChangeVersion == version && session.HistoryCount == history && source.Draft == before && !source.Modified );
            Check( studio.GlobalStatus.Text == ReferenceUiText.RefreshCitationsRevisionOnly && Preserved( original, bytes ) );
            studio.CloseTestSession();
        } );

        // Issue #394 (stale-source guard; invalid drafts preserved; queries/preview/cancel leave dirty/history unchanged): a library that
        // changes while the preview is open, and an invalid draft, refuse the refresh with their reason and leave the book as it was.
        Test( "Refresh citations refuses a library that changed while its preview was open and an invalid draft, keeping the draft and the book",
            () =>
        {
            var ( studio, original, originalBytes ) = OpenRefreshBook();
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "As shown", 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var ( before, history ) = ( buffer.Draft, studio.Session.HistoryCount );

            var ( stale, changing ) = OpenViewDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            studio.Session.ChangeCitations( studio.Session.Project.Citations, studio.Session.Project.Citations with
            {
                StyleLocale = "sr-Latn-RS"
            } );
            InvokeTextDialogButton( stale, ReferenceUiText.RefreshCitationsApply, changing );
            Check( buffer.Draft == before && studio.Session.HistoryCount == history + 1 && studio.GlobalStatus.Text == ReferencesErrors.CitationLibraryChanged,
                "A refresh previewed before the library changed was applied: " + studio.GlobalStatus.Text );

            code.Text = "<html><p>";
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "refresh-citations" );
            Check( buffer is { Draft: "<html><p>", Error: not null } && studio.GlobalStatus.Text == CoreErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, "book.xhtml" ) &&
                   studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == before && Preserved( original, originalBytes ),
                "An invalid draft was replaced or the refresh ran: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );
    }

    // Issue #394 (record relevant native screenshots; localize UI): the refresh preview with its change, the linked text it keeps and
    // the findings, in each application theme, so a person can review its layout.
    private void CaptureCitationRefresh() => Test( "The citation refresh preview with its changes, kept linked text and findings renders in each application theme",
        () =>
    {
        var ( studio, _, _ ) = OpenRefreshBook();
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "As shown", 0 );
        CaptureDialogInEachTheme<CitationRefreshDialog>( studio, "refresh-citations", "citation-refresh",
            dialog => Check( RefreshChangeTexts( dialog ).Length == 1, "The capture lists no change" ) );
    } );
}
