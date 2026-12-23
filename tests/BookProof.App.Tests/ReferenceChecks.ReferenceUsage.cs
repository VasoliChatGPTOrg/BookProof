using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    private const string LaterCitationText = "(Kant 1793, 12)";

    // #467 and #659 (e480dd6f). Both timings use the same linked citation and initial Code selection.
    private ( StudioWindow Studio, TextEditor Code, string Original ) OpenUsedSource()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Notes</title></head><body><p id='p1'>See (Kant, 1790).</p></body></html>";
        var ( studio, code, original ) = OpenSourceSelection( source, "See", 3 );
        var item = CitationLinkRecords[ 0 ];
        studio.Session.ChangeCitations( studio.Session.Project.Citations,
            new()
            {
                Items = [ item ],
                Occurrences = [ UsedCitation( "p1", CitationLinkText, "See ", new CitationItem( item.Key ) ) ]
            } );
        return ( studio, code, original );
    }

    private static CitationOccurrence UsedCitation( string element, string text, string lead, params CitationItem[] items ) =>
        new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( "book.xhtml", element, text, lead.Length ), [ .. items ] );

    /// <summary>Deletes the paragraph of the third citation in the editor, which leaves its citation without a place.</summary>
    private static void LoseThirdCitation( StudioWindow studio )
    {
        Execute( studio, "view-code" );
        var edited = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
        studio.Session.UpdateDraft( edited, edited.Draft.Replace( "<p id='p3'>Lost (Kant, 1790).</p>", "", StringComparison.Ordinal ) );
        Execute( studio, "apply-drafts" );
        Assert.True( !studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "p3", StringComparison.Ordinal ) && studio.Session.Project.Citations.Occurrences.Length == 3, "The fixture did not lose the place of its third citation" );
        studio.Session.MarkSaved();
    }

    private static BibliographicKey FirstRecord => CitationLinkRecords[ 0 ].Key;

    private static BibliographicKey SecondRecord => CitationLinkRecords[ 1 ].Key;

    private static PaneControls Sources( StudioWindow studio ) => Pane( studio, "StudioSources" );

    /// <summary>The row of a record of the project's library with the number of its citations.</summary>
    private static string SourceRow( int record, int uses ) => UiText.Format( ControlsText.TwoPartDetail,
        CitationRecordText.Describe( CitationLinkRecords[ record ] ),
        UiText.Format( ReferenceUiText.ReferenceUsageCitations, uses ) );

    private static string PlaceRow( int order, string text ) => UiText.Format( ReferenceUiText.ReferenceUsageLocationRow, order, "book.xhtml", text );

    private static string PlaceRow( int order, string text, string locator, string value ) => UiText.Format( ReferenceUiText.ReferenceUsageLocatorRow, PlaceRow( order, text ), locator, value );

    // #467/#659: a place resolved against an older draft must never replace the reader's new Code selection. The dialog of 8c60a4f4 was
    // answered after the change; the pane that took its place stays open while the reader types.
    [ AvaloniaFact( DisplayName = "Used sources discards a location after the draft changes while its place is listed" ) ]
    public void StaleReferenceUsageChecks()
    {
        var ( studio, code, original ) = OpenUsedSource();
        Execute( studio, "reference-usage" );
        var sources = Sources( studio );
        Assert.True( sources.Rows( "Places" ) is [ var listed ] && listed == PlaceRow( 1, CitationLinkText ) && !sources.Visible( "Drafts" ), "Used sources does not list the linked citation" );
        const string replacement = "New selection";
        var draft = original.Replace( "See", replacement, StringComparison.Ordinal );
        code.Text = draft;
        code.Select( draft.IndexOf( replacement, StringComparison.Ordinal ), replacement.Length );
        Dispatcher.UIThread.RunJobs();
        Pump( sources.PressAsync( "GoTo" ) );
        Assert.True( studio.GlobalStatus.Text == ReferenceUiText.ReferenceUsageContextChanged, "Used sources accepted a stale citation" );
        Assert.True( code.Text == draft && code.SelectedText == replacement, "A stale citation replaced the new draft or its selection" );
        Assert.True( sources.Visible( "Drafts" ), "Used sources does not say that the unapplied edit is left out" );
    }

    // #659, #467 (e480dd6f). An offset in committed XHTML may already be wrong before
    // Used sources opens. Preserve the draft and its selection even when the pane made no edits.
    [ AvaloniaFact( DisplayName = "Used sources preserves a draft that already moved the cited text before opening" ) ]
    public void PendingReferenceUsageChecks()
    {
        var ( studio, code, original ) = OpenUsedSource();
        var session = studio.Session;
        const string introduction = "As noted in the later edition by";
        var expected = original.Replace( "See", introduction, StringComparison.Ordinal );
        code.Text = expected;
        code.Select( code.Text.IndexOf( introduction, StringComparison.Ordinal ), introduction.Length );
        Dispatcher.UIThread.RunJobs();
        var history = session.HistoryCount;
        Execute( studio, "reference-usage" );
        var sources = Sources( studio );
        Assert.True( sources.Enabled( "GoTo" ), "The place that the draft moved is not offered" );
        Pump( sources.PressAsync( "GoTo" ) );
        Assert.True( studio.GlobalStatus.Text == ReferenceUiText.ReferenceUsageContextChanged );
        Assert.True( code.SelectedText == introduction && code.Text == expected );
        Assert.True( session.HistoryCount == history );
    }

    // Issue #467 ("Reuse existing Zotero/CSL provider and citation model; ... used sources and linked document
    // locations ...; Exact anchor selection and navigation; distinguish absent provider from demo data, no fake Zotero
    // connection"; "Test local provider/import and offline states, multiple locators ..., original editor controls"):
    // the used sources are the project's own library and citations, each place with its own locator; a found place is
    // opened in the real editor, a lost place says why, an empty library offers nothing, the records are searched by
    // their own fields and state their origin ("catalog search, item details"), and nothing is changed. The docked pane
    // took the place of the modal dialog of 8c60a4f4, so the checks read its lists and press its buttons.
    [ AvaloniaFact( DisplayName = "Used sources lists the project's library with the places that cite each record, opens a found place and states a lost one without changing the book" ) ]
    public void ReferenceUsageChecks()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body><p id='p1'>As shown (Kant, 1790) here.</p><p id='p2'>Again (Kant 1793, 12).</p><p id='p3'>Lost (Kant, 1790).</p></body></html>";
        var studio = OpenRevisionSource( source );
        Assert.True( studio.SearchCommandsFor( UiText.ReferenceUsageCommandTitle ).Single( match => match.Id == "reference-usage" ).DisabledReason == ReferenceUiText.ImportABibliographicLibraryFirst,
            "Used sources were offered for a project without a bibliographic library" );

        var lost = UsedCitation( "p3", CitationLinkText, "Lost ", new CitationItem( FirstRecord ) );
        GiveCitationRecords( studio,
            UsedCitation( "p2", LaterCitationText, "Again ", new CitationItem( SecondRecord, "chapter", "12" ) ),
            UsedCitation( "p1", CitationLinkText, "As shown ", new( FirstRecord, "page", "5" ), new( SecondRecord ) ),
            lost );
        LoseThirdCitation( studio );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the sources." );
        var ( version, library ) = ( studio.Session.ChangeVersion, studio.Session.Project.Citations );

        // The pane opens when it is asked for, with the search ready, on the first cited record and its first place.
        Assert.True( studio.ToolDock!.IsHidden( ReferencesModule.SourcesPane ), "The sources open without being asked for" );
        Execute( studio, "view-design", "reference-usage" );
        var sources = Sources( studio );
        Assert.True( studio.ToolDock.IsSelected( ReferencesModule.SourcesPane ) && sources.Find<TextBox>( "Filter" ).IsFocused, "The command does not show the sources with their search" );
        Assert.True( sources.Rows( "Records" ).SequenceEqual( [ SourceRow( 0, 2 ), SourceRow( 1, 2 ) ] ) && sources.Chosen( "Records" ) == SourceRow( 0, 2 )
               && sources.Text( "Summary" ) == UiText.Format( ReferenceUiText.ReferenceUsageSummary, 2, 2, 0, 3, 1 ),
            "The pane does not list the project's records with their citation counts: " + string.Join( " | ", sources.Rows( "Records" ) ) );
        var lostRow = UiText.Format( ReferenceUiText.ReferenceUsageLostRow, "book.xhtml", CitationLinkText, ReferenceUiText.ReferenceUsageMissing );
        Assert.True( sources.Rows( "Places" ).SequenceEqual( [ PlaceRow( 1, CitationLinkText, ReferenceUiText.CitationLocatorPage, "5" ), lostRow ] ) && sources.Chosen( "Places" ) == sources.Rows( "Places" )[ 0 ] && sources.Enabled( "GoTo" ),
            "The places of the first record are not listed with locator and lost state: " + string.Join( " | ", sources.Rows( "Places" ) ) );
        Assert.True( sources.Text( "Details" ) == UiText.Format( ReferenceUiText.ReferenceUsageOrigin, "bibtex", "kant.bib" ) && sources.Text( "Details" ) == ReferenceUsageText.Details( CitationLinkRecords[ 0 ] ),
            "The chosen record does not state where it was imported from: " + sources.Text( "Details" ) );
        SaveCapture( studio, "reference-sources.png" );

        // A lost place opens nothing, also when a command still names it.
        Pump( sources.ChooseAsync( "Places", lostRow ) );
        Assert.False( sources.Enabled( "GoTo" ), "A lost place can be opened" );
        Execute( studio, ReferenceCommandBindings.UsagePrefix + lost.Id );
        Assert.True( studio.GlobalStatus.Text == ReferenceUiText.ReferenceUsageContextChanged, "A lost citation was opened: " + studio.GlobalStatus.Text );

        // Another record lists its own places in reading order. A found place is opened in the editor.
        Pump( sources.ChooseAsync( "Records", SourceRow( 1, 2 ) ) );
        Assert.True( sources.Rows( "Places" ).SequenceEqual( [ PlaceRow( 1, CitationLinkText ), PlaceRow( 2, LaterCitationText, ReferenceUiText.CitationLocatorChapter, "12" ) ] ) && sources.Chosen( "Places" ) == PlaceRow( 1, CitationLinkText ),
            "Choosing another record did not list its places: " + string.Join( " | ", sources.Rows( "Places" ) ) );
        Pump( sources.ChooseAsync( "Places", "2." ) );
        Pump( sources.PressAsync( "GoTo" ) );
        Assert.True( studio.State.ActivePath == "book.xhtml" && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.ReferenceUsageOpened, "book.xhtml" ), "A found citation was not opened: " + studio.GlobalStatus.Text );
        var opened = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( studio.State.Editor == EditorView.Code && opened.SelectedText == LaterCitationText, "The opened citation's text is not selected in Code: " + opened.SelectedText );

        // #467 "catalog search": the search narrows the records by their own fields and an unmatched search lists none.
        var filter = sources.Find<TextBox>( "Filter" );
        filter.Text = "1790";
        Assert.True( sources.Rows( "Records" ).SequenceEqual( [ SourceRow( 0, 2 ) ] ) && sources.Chosen( "Records" ) == SourceRow( 0, 2 ) && sources.Rows( "Places" ).Length == 2 && sources.Enabled( "GoTo" ),
            "Searching for a date did not narrow the records to the one that states it" );
        filter.Text = "no such source";
        Assert.True( sources.Rows( "Records" ).Length == 0 && sources.Rows( "Places" ).Length == 0 && !sources.Enabled( "GoTo" ) && sources.Text( "Details" ) == "", "An unmatched search still lists a record or offers a place" );
        filter.Text = "";
        Assert.True( sources.Rows( "Records" ).Length == 2 && sources.Chosen( "Records" ) == SourceRow( 0, 2 ), "Clearing the search did not bring every record back" );

        Assert.True( studio.Session.ChangeVersion == version && ReferenceEquals( studio.Session.Project.Citations, library ), "Used sources changed the session or the library" );
        Assert.True( buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ), "Used sources changed the book or the draft" );
    }

    // Issue #467 ("current caret and existing citation actions", "preserve original text on unlink", "Test ... citation
    // editing/Undo/export, original editor controls"): the pane chooses the citation that the caret enters in Code or in
    // Design and starts the citation commands for what is chosen. A changed or removed link is one undoable step, and the
    // exported book keeps its text.
    [ AvaloniaFact( DisplayName = "The Sources pane follows the caret in Code and Design and edits, unlinks and cites through the undoable citation commands" ) ]
    public void ReferenceSourcesCommandChecks()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body><p id='p1'>As shown (Kant, 1790) here.</p><p id='p2'>Again (Kant 1793, 12).</p></body></html>";
        var studio = OpenRevisionSource( source );
        GiveCitationRecords( studio, UsedCitation( "p1", CitationLinkText, "As shown ", new CitationItem( FirstRecord, "page", "5" ) ), UsedCitation( "p2", LaterCitationText, "Again ", new CitationItem( SecondRecord ) ) );
        var ( library, baseline, history ) = ( studio.Session.Project.Citations, Snapshot( studio.Session.Project.After! ), studio.Session.HistoryCount );
        Execute( studio, "view-code", "reference-usage" );
        var sources = Sources( studio );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "1793, 12", 2 );
        AssertFollows( SourceRow( 1, 1 ), PlaceRow( 2, LaterCitationText ) );
        Execute( studio, "view-design" );
        SelectDesignText( studio, "p1", "As shown (Ka".Length, "As shown (Ka".Length );
        AssertFollows( SourceRow( 0, 1 ), PlaceRow( 1, CitationLinkText, ReferenceUiText.CitationLocatorPage, "5" ) );

        CitationOccurrence? offered = null;
        studio.DialogAnswers.CitationEdit = occurrence =>
        {
            offered = occurrence;
            return Task.FromResult<CitationItem[]?>( [ new( FirstRecord, "page", "44" ) ] );
        };
        Pump( sources.PressAsync( "Edit" ) );
        Assert.True( offered == library.Occurrences[ 0 ] && sources.Rows( "Places" ).SequenceEqual( [ PlaceRow( 1, CitationLinkText, ReferenceUiText.CitationLocatorPage, "44" ) ] ) && studio.Session.HistoryCount == history + 1,
            "The pane does not show the edited citation: " + string.Join( " | ", sources.Rows( "Places" ) ) );
        Execute( studio, "undo" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( sources.Rows( "Places" ).SequenceEqual( [ PlaceRow( 1, CitationLinkText, ReferenceUiText.CitationLocatorPage, "5" ) ] ), "Undo did not bring the former locator back" );

        Pump( sources.PressAsync( "Unlink" ) );
        Assert.True( studio.Session.Project.Citations.Occurrences.SequenceEqual( [ library.Occurrences[ 1 ] ] ) && sources.Visible( "NoPlaces" ) && !sources.Enabled( "Unlink" )
            && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.CitationsUnlinked, 1 ),
            "The chosen citation was not unlinked: " + studio.GlobalStatus.Text );
        var exported = Completed( Book.LoadBytesAsync( "unlinked.epub", Completed( studio.Session.Project.After!.ExportBytesAsync() ) ) );
        Assert.True( Preserved( studio.Session.Project.After!, baseline ) && exported.GetDocumentSource( "book.xhtml" ).Contains( "As shown (Kant, 1790) here.", StringComparison.Ordinal ), "Unlinking changed the text of the book or of its export" );
        Execute( studio, "undo" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.Session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences ) && sources.Enabled( "Unlink" ), "Undo did not restore the link" );

        // A new citation starts with the record that is chosen in the pane, and the pane goes to the place it was written at.
        studio.DialogAnswers.CitationInsert = _ => Task.FromResult<CitationInsertChoice?>( new( [ new( SecondRecord ) ], CitationPlacement.AtCaret ) );
        Pump( sources.ChooseAsync( "Records", SourceRow( 1, 1 ) ) );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "here.", 4 );
        Pump( sources.ChooseAsync( "Records", SourceRow( 1, 1 ) ) );
        Pump( sources.PressAsync( "Cite" ) );
        Assert.True( studio.DialogAnswers.CitedSource == CslItemData.IdOf( SecondRecord ), "The new citation does not start with the chosen source: " + studio.DialogAnswers.CitedSource );
        Assert.True( studio.Session.Project.Citations.Occurrences.Length == 3 && sources.Chosen( "Records" ) == SourceRow( 1, 2 ),
            "The pane does not list the new citation: " + string.Join( " | ", sources.Rows( "Records" ) ) );
        return;

        void AssertFollows( string record, string place )
        {
            Pump( studio.WhenIdleAsync() );
            Assert.Equal( ( record, place ), ( sources.Chosen( "Records" ), sources.Chosen( "Places" ) ) );
        }
    }

    // Issue #467 ("Native Avalonia GUI/Core tests and real screenshots per #399"): the pane beside the text with a found place and its
    // locator, a lost place and the generated bibliography, so a person can review it in each application theme.
    internal void CaptureReferenceSources( GuiCaptureReport report )
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body><h1 id='h1'>The judgement of taste</h1><p id='p1'>As shown (Kant, 1790) here, the judgement of taste claims universal assent.</p><p id='p2'>Again (Kant 1793, 12), now with the remarks of the second edition.</p><p id='p3'>Lost (Kant, 1790).</p></body></html>";
        var studio = OpenRevisionSource( source );
        GiveCitationRecords( studio,
            UsedCitation( "p1", CitationLinkText, "As shown ", new( FirstRecord, "page", "5" ), new( SecondRecord ) ),
            UsedCitation( "p2", LaterCitationText, "Again ", new CitationItem( SecondRecord, "chapter", "12" ) ),
            UsedCitation( "p3", CitationLinkText, "Lost ", new CitationItem( FirstRecord ) ) );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='p3'>", 0 );
        var ( dialog, inserting ) = OpenViewDialog<BibliographyDialog>( studio, "insert-bibliography" );
        InvokeTextDialogButton( dialog, ReferenceUiText.BibliographyInsert, inserting );
        LoseThirdCitation( studio );

        // The first visit of the References workspace opens its panes with the sources in front.
        Execute( studio, "view-design", "workspace-references" );
        var sources = Sources( studio );
        Assert.True( sources.Enabled( "GoToBibliography" ) && sources.Rows( "Places" ).Length == 2, "The capture has no bibliography or no places: " + studio.GlobalStatus.Text );
        CapturePane( report, studio, "sources" );
    }
}
