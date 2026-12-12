using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #467/#659: a place resolved against an older draft must never replace the reader's new Code selection.
    private void StaleReferenceUsageChecks() => Test( "Used sources discards a location after the draft changes in the dialog",
        () =>
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Notes</title></head><body><p id='p1'>See (Kant, 1790).</p></body></html>";
        var ( studio, code, original ) = OpenSourceSelection( source, "See", 3 );
        var item = CitationLinkRecords[ 0 ];
        var anchor = new CitationAnchor( "book.xhtml", "p1", CitationLinkText, "See ".Length );
        studio.Session.ChangeCitations( studio.Session.Project.Citations,
            new()
            {
                Items = [ item ],
                Occurrences = [ new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, [ new( item.Key ) ] ) ]
            } );
        const string replacement = "New selection";
        var draft = original.Replace( "See", replacement, StringComparison.Ordinal );
        studio.DialogAnswers.ReferenceUsage = usage =>
        {
            code.Text = draft;
            code.Select( draft.IndexOf( replacement, StringComparison.Ordinal ), replacement.Length );
            Dispatcher.UIThread.RunJobs();
            return Task.FromResult<ReferenceLocation?>( usage.References.Single().Locations.Single() );
        };
        Execute( studio, "reference-usage" );
        Check( studio.GlobalStatus.Text == ReferenceUiText.ReferenceUsageContextChanged, "Used sources accepted a stale citation" );
        Check( code.Text == draft && code.SelectedText == replacement, "A stale citation replaced the new draft or its selection" );
        studio.CloseTestSession();
    } );

    // Issue #467 ("Reuse existing Zotero/CSL provider and citation model; ... used sources and linked document
    // locations ...; Exact anchor selection and navigation; distinguish absent provider from demo data, no fake Zotero
    // connection"; "Test local provider/import and offline states, multiple locators ..., original editor controls"):
    // the used sources are the project's own library and citations, each place with its own locator; a found place is
    // opened in the real editor, a lost place says why, an empty library offers nothing, the records are searched by
    // their own fields and state their origin ("catalog search, item details"), and nothing is changed.
    private void ReferenceUsageChecks() => Test( "Used sources lists the project's library with the places that cite each record, opens a found place and states a lost one without changing the book",
        () =>
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body><p id='p1'>As shown (Kant, 1790) here.</p><p id='p2'>Again (Kant 1793, 12).</p><p id='p3'>Lost (Kant, 1790).</p></body></html>";
        var studio = OpenRevisionSource( source );
        Check( studio.SearchCommandsFor( UiText.ReferenceUsageCommandTitle ).Single( match => match.Id == "reference-usage" ).DisabledReason == ReferenceUiText.ImportABibliographicLibraryFirst,
            "Used sources were offered for a project without a bibliographic library" );

        var ( first, second ) = ( CitationLinkRecords[ 0 ].Key, CitationLinkRecords[ 1 ].Key );
        CitationItem early = new( first, "page", "5" ), also = new( second ), late = new( second, "chapter", "12" ), lost = new( first );
        studio.Session.ChangeCitations( studio.Session.Project.Citations,
            new()
            {
                Items = [ .. CitationLinkRecords ],
                Occurrences = [ Cited( "p2", "(Kant 1793, 12)", "Again ".Length, late ), Cited( "p1", "(Kant, 1790)", "As shown ".Length, early, also ), Cited( "p3", "(Kant, 1790)", "Lost ".Length, lost ) ]
            } );

        // The paragraph of the third citation is then deleted in the editor, which leaves its citation without a place.
        Execute( studio, "view-code" );
        var edited = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
        studio.Session.UpdateDraft( edited, edited.Draft.Replace( "<p id='p3'>Lost (Kant, 1790).</p>", "", StringComparison.Ordinal ) );
        Execute( studio, "apply-drafts" );
        Check( !studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "p3", StringComparison.Ordinal ) && studio.Session.Project.Citations.Occurrences.Length == 3, "The fixture did not lose the place of its third citation" );
        studio.Session.MarkSaved();
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the sources." );
        var ( version, library ) = ( studio.Session.ChangeVersion, studio.Session.Project.Citations );

        ReferenceUsage? offered = null;
        Func<ReferenceUsage, ReferenceLocation?> answer = _ => null;
        studio.DialogAnswers.ReferenceUsage = usage =>
        {
            offered = usage;
            return Task.FromResult( answer( usage ) );
        };

        // The request is the project's own library: both records, their places in reading order and the lost place.
        Show( _ => null );
        var usage = offered!;
        Check( usage is { Citations: 3, NotFound: 1, Used: 2, Unused: 0 } && usage.References.Select( reference => reference.Item ).SequenceEqual( CitationLinkRecords )
            && usage.References[ 0 ].Locations.Select( place => ( place.Item, place.Order ) ).SequenceEqual( [ ( early, 1 ), ( lost, ( int? ) null ) ] )
            && usage.References[ 1 ].Locations.Select( place => ( place.Item, place.Order ) ).SequenceEqual( [ ( also, 1 ), ( late, ( int? ) 2 ) ] ),
            "The used sources are not the project's records with their places and locators" );

        // A found place is opened in the editor; a lost place opens nothing.
        Execute( studio, "view-design" );
        Show( shown => shown.References[ 1 ].Locations[ 1 ] );
        Check( studio.State.ActivePath == "book.xhtml" && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.ReferenceUsageOpened, "book.xhtml" ), "A found citation was not opened: " + studio.GlobalStatus.Text );
        var opened = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( studio.State.Editor == EditorView.Code && opened.SelectedText == "(Kant 1793, 12)", "The opened citation's text is not selected in Code: " + opened.SelectedText );
        Show( shown => shown.References[ 0 ].Locations[ 1 ] );
        Check( studio.GlobalStatus.Text == ReferenceUiText.ReferenceUsageContextChanged, "A lost citation was opened: " + studio.GlobalStatus.Text );

        // The native dialog opens on the first cited record, lists its places and enables opening only for a found place.
        var dialog = new ReferenceUsageDialog( usage );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var sources = Find<ListBox>( dialog, "ReferenceUsageSources" );
        var places = Find<ListBox>( dialog, "ReferenceUsageLocations" );
        var go = Find<Button>( dialog, "ReferenceUsageGoTo" );
        Check( sources.SelectedIndex == 0 && Rows( sources ).SequenceEqual( usage.References.Select( ReferenceUsageText.Row ) ) && Rows( sources )[ 0 ] == UiText.Format( ReferenceUiText.ReferenceUsageSourceRow, CitationRecordText.Describe( CitationLinkRecords[ 0 ] ), 2 )
               && Find<TextBlock>( dialog, "ReferenceUsageSummary" ).Text == UiText.Format( ReferenceUiText.ReferenceUsageSummary, 2, 2, 0, 3, 1 ),
            "The dialog does not list the records with their citation counts" );
        Check( Rows( places ).SequenceEqual(
            [
                UiText.Format( ReferenceUiText.ReferenceUsageLocatorRow, UiText.Format( ReferenceUiText.ReferenceUsageLocationRow, 1, "book.xhtml", "(Kant, 1790)" ), ReferenceUiText.CitationLocatorPage, "5" ),
                UiText.Format( ReferenceUiText.ReferenceUsageLostRow, "book.xhtml", "(Kant, 1790)", ReferenceUiText.ReferenceUsageMissing )
            ] ) && places.SelectedIndex == 0 && go.IsEnabled,
            "The places of the first record are not listed with locator and lost state: " + string.Join( " | ", Rows( places ) ) );
        var details = Find<TextBlock>( dialog, "ReferenceUsageDetails" );
        Check( details.Text == UiText.Format( ReferenceUiText.ReferenceUsageOrigin, "bibtex", "kant.bib" ) && details.Text == ReferenceUsageText.Details( CitationLinkRecords[ 0 ] ),
            "The chosen record does not state where it was imported from: " + details.Text );
        SaveCapture( dialog, "reference-usage-dialog.png" );
        places.SelectedIndex = 1;
        Check( !go.IsEnabled, "A lost place can be opened" );
        sources.SelectedIndex = 1;
        Check( Rows( places ).Length == 2 && Rows( places )[ 1 ] == UiText.Format( ReferenceUiText.ReferenceUsageLocatorRow, UiText.Format( ReferenceUiText.ReferenceUsageLocationRow, 2, "book.xhtml", "(Kant 1793, 12)" ), ReferenceUiText.CitationLocatorChapter, "12" ) && go.IsEnabled,
            "Choosing another record did not list its places" );

        // #467 "catalog search": the search narrows the records by their own fields and an unmatched search lists none.
        var filter = Find<TextBox>( dialog, "ReferenceUsageFilter" );
        filter.Text = "1793";
        Check( Rows( sources ).SequenceEqual( [ ReferenceUsageText.Row( usage.References[ 1 ] ) ] ) && sources.SelectedIndex == 0 && Rows( places ).Length == 2 && go.IsEnabled,
            "Searching for a date did not narrow the records to the one that states it" );
        filter.Text = "no such source";
        Check( Rows( sources ).Length == 0 && Rows( places ).Length == 0 && !go.IsEnabled && details.Text == "", "An unmatched search still lists a record or offers a place" );
        filter.Text = "";
        Check( Rows( sources ).Length == 2 && sources.SelectedIndex == 0, "Clearing the search did not bring every record back" );

        Check( studio.Session.ChangeVersion == version && ReferenceEquals( studio.Session.Project.Citations, library ), "Used sources changed the session or the library" );
        CloseKeepingDraft( studio, dialog, buffer, draft, baseline, "Used sources changed the book or the draft" );
        return;

        static CitationOccurrence Cited( string element, string text, int start, params CitationItem[] items ) => new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( "book.xhtml", element, text, start ), [ .. items ] );

        void Show( Func<ReferenceUsage, ReferenceLocation?> choose )
        {
            answer = choose;
            Execute( studio, "reference-usage" );
        }

        string[] Rows( ListBox list ) => [ .. list.Items.Select( row => row!.ToString()! ) ];
    } );
}
