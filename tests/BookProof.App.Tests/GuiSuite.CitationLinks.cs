using Vipl.BookProof.App.Dialogs.References;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string CitationLinkSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body><p>As shown (<em>Kant</em>, 1790) here.</p></body></html>";
    private const string CitationLinkText = "(Kant, 1790)";

    private static readonly BibliographicItem[] CitationLinkRecords = [
        new( new( "bibtex", "kant.bib", "kant1790" ), new()
        {
            Title = "Kritik der Urteilskraft", Date = "1790", Creators = [ new( "author", "Kant", "Immanuel" ) ]
        } ),
        new( new( "bibtex", "kant.bib", "kant1793" ), new()
        {
            Title = "Kritik der Urteilskraft", Date = "1793", Edition = "2", Creators = [ new( "author", "Kant", "Immanuel" ) ]
        } ) ];

    /// <summary>The citation source open in Code with the bracketed citation selected and the project library holding two editions.</summary>
    private ( StudioWindow Studio, TextEditor Code, string Original ) OpenCitationSelection( bool withRecords = true )
    {
        var opened = OpenSourceSelection( CitationLinkSource, "(<em>", "(<em>Kant</em>, 1790)".Length );
        if ( withRecords )
        {
            GiveCitationRecords( opened.Studio );
        }

        return opened;
    }

    /// <summary>Puts both Kant editions into the project library as a saved state, as an import followed by Save leaves it.</summary>
    private static void GiveCitationRecords( StudioWindow studio )
    {
        studio.Session.ChangeCitations( studio.Session.Project.Citations, new()
        {
            Items = [ .. CitationLinkRecords ]
        } );
        studio.Session.MarkSaved();
    }

    private void CitationLinkChecks()
    {
        Test( "Link existing citation records the selected Code text for the chosen edition and locator, keeps the source, and Undo or Cancel leave no link",
            () =>
        {
            var ( empty, _, _ ) = OpenCitationSelection( false );
            Check( empty.SearchCommandsFor( "link-citation" ).Single( match => match.Id == "link-citation" ).DisabledReason == ReferenceUiText.ImportABibliographicLibraryFirst,
                "Linking was offered without a bibliographic library" );
            empty.CloseTestSession();

            var ( studio, code, original ) = OpenCitationSelection();
            var history = studio.Session.HistoryCount;
            CitationLinkTarget? offered = null;
            studio.DialogAnswers.CitationLink = ( target, _ ) =>
            {
                offered = target;
                return Task.FromResult<CitationItem[]?>( null );
            };
            Execute( studio, "link-citation" );
            Check( offered is { Text: CitationLinkText, ElementId: "bookproof-citation-1" } && studio.Session.Project.Citations.Occurrences.IsEmpty
                && studio.Session.HistoryCount == history && !studio.Session.Dirty && code.Text == original,
                "Cancelling the link changed the project or did not offer the visible citation text: " + offered );

            studio.DialogAnswers.CitationLink = null;
            var ( dialog, linking ) = OpenTextDialog<CitationLinkDialog>( studio, "link-citation" );
            var records = Find<ListBox>( dialog, "CitationLinkRecords" );
            Find<TextBox>( dialog, "CitationLinkFilter" ).Text = "1793";
            Dispatcher.UIThread.RunJobs();
            Check( records.Items.Count == 1, "The filter did not narrow the records to the chosen edition: " + string.Join( " | ", records.Items ) );
            records.SelectedIndex = 0;
            Find<ComboBox>( dialog, "CitationLinkLocatorType" ).SelectedIndex = 1;
            Check( !Find<Button>( dialog, "CitationLinkApply" ).IsEnabled, "A locator without a value could be linked" );
            Find<TextBox>( dialog, "CitationLinkLocatorValue" ).Text = "12";
            InvokeTextDialogButton( dialog, ReferenceUiText.LinkCitation, linking );

            var occurrence = studio.Session.Project.Citations.Occurrences.Single();
            var book = studio.Session.Project.After!;
            Check( occurrence is { Ownership: CitationOwnership.LinkedExisting, Anchor.Text: CitationLinkText } && occurrence.Items.Single() == new CitationItem( CitationLinkRecords[ 1 ].Key, "page", "12" )
                && CitationAnchors.Resolve( book, occurrence.Anchor ).Status == CitationAnchorStatus.Resolved
                && book.GetDocumentSource( "book.xhtml" ) == original.Replace( "<p>", "<p id=\"bookproof-citation-1\">", StringComparison.Ordinal ),
                "The link was not recorded for the chosen edition and locator, or the visible text changed: " + book.GetDocumentSource( "book.xhtml" ) );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original && studio.Session.Project.Citations.Occurrences.IsEmpty
                && studio.Session.Project.Citations.Items.Length == 2,
                "One Undo did not remove the ID and the link together" );
            studio.CloseTestSession();
        } );

        // Issue #395: unlinking citations previews the selection, document and book scopes and removes only the confirmed links,
        // keeping the text and records. Issue #501 (TD-54): the Code editor of the selection is not read, so it is a discard.
        Test( "Unlink citations previews the selection, document and book scopes, removes only the confirmed links and keeps the text and records",
            () =>
        {
            var ( studio, _, original ) = OpenCitationSelection();
            var anchor = new CitationAnchor( "book.xhtml", "cited", CitationLinkText, "As shown ".Length );
            Pump( studio.Session.Project.After!.ReplaceDocumentSourceAsync( "book.xhtml", original.Replace( "<p>", "<p id='cited'>", StringComparison.Ordinal ) ) );
            var library = studio.Session.Project.Citations;
            studio.Session.ChangeCitations( library, library with
            {
                Occurrences = [ new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, [ new( CitationLinkRecords[ 0 ].Key ) ] ) ]
            } );
            var linked = studio.Session.Project.Citations;
            var source = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var ( cancel, cancelling ) = OpenTextDialog<UnlinkCitationsDialog>( studio, "unlink-citations" );
            InvokeTextDialogButton( cancel, ControlsText.Cancel, cancelling );
            Check( ReferenceEquals( studio.Session.Project.Citations, linked ), "Cancelling the unlink changed the links" );

            var ( dialog, unlinking ) = OpenTextDialog<UnlinkCitationsDialog>( studio, "unlink-citations" );
            Find<ComboBox>( dialog, "UnlinkCitationsScope" ).SelectedIndex = 2;
            InvokeTextDialogButton( dialog, ReferenceUiText.UnlinkCitations, unlinking );
            Check( studio.Session.Project.Citations.Occurrences.IsEmpty && studio.Session.Project.Citations.Items.Length == CitationLinkRecords.Length
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
                "Unlinking removed records or changed the text: " + studio.GlobalStatus.Text );
            Check( studio.SearchCommandsFor( "unlink-citations" ).Single( match => match.Id == "unlink-citations" ).DisabledReason == ReferenceUiText.NoLinkedCitations,
                "Unlink stayed available without links" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.Citations.Occurrences.SequenceEqual( linked.Occurrences ), "Undo did not restore the link" );
            studio.CloseTestSession();
        } );

        // Issue #389: editing a citation opens the linked citation at the selection and changes its records and locator without a
        // duplicate insertion, keeping its identity and text, in one undoable step. Issue #501 (TD-54): neither the selection's
        // Code editor nor the original source is read, so both are discards.
        Test( "Edit citation opens the linked citation at the selection, reorders and adds records with a locator, keeps its identity and text, and undoes in one step",
            () =>
        {
            var ( studio, _, _ ) = OpenCitationSelection();
            Execute( studio, "edit-citation" );
            Check( studio.GlobalStatus.Text == ReferenceUiText.SelectALinkedCitation || studio.SearchCommandsFor( "edit-citation" ).Single( match => match.Id == "edit-citation" ).DisabledReason == ReferenceUiText.NoLinkedCitations,
                "Editing was offered for unlinked text" );
            studio.DialogAnswers.CitationLink = ( _, records ) => Task.FromResult<CitationItem[]?>( [ new( records[ 0 ].Key ) ] );
            Execute( studio, "link-citation" );
            var linked = studio.Session.Project.Citations.Occurrences.Single();
            var source = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "1790", 0 );

            var ( dialog, editing ) = OpenTextDialog<CitationEditDialog>( studio, "edit-citation" );
            Find<ComboBox>( dialog, "CitationEditRecords" ).SelectedIndex = 1;
            foreach ( var button in new[] { "CitationEditAdd", "CitationEditUp" } )
            {
                ClickNamed( dialog, button );
            }
            Find<ComboBox>( dialog, "CitationEditLocatorType" ).SelectedIndex = 1;
            Find<TextBox>( dialog, "CitationEditLocatorValue" ).Text = "5";
            Dispatcher.UIThread.RunJobs();
            InvokeTextDialogButton( dialog, ControlsText.Save, editing );

            var edited = studio.Session.Project.Citations.Occurrences.Single();
            Check( edited.Id == linked.Id && edited.Anchor == linked.Anchor
                && edited.Items.SequenceEqual( [ new CitationItem( CitationLinkRecords[ 1 ].Key, "page", "5" ), new CitationItem( CitationLinkRecords[ 0 ].Key ) ] )
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && code.Text == source,
                "The edit did not reorder and add the records with the locator, or it changed the citation's identity or text: " + string.Join( ", ", edited.Items ) );
            Execute( studio, "undo" );
            Check( studio.Session.Project.Citations.Occurrences.Single().Items.SequenceEqual( linked.Items ), "Undo did not restore the previous records" );
            studio.CloseTestSession();
        } );
    }

    /// <summary>Clicks the named button of a window as the reader does.</summary>
    private static void ClickNamed( Window window, string name ) => Find<Button>( window, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
}
