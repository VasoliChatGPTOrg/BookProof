namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string CitationStyleBookSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Citations</title></head><body>" +
        "<p id='c1'>As shown (Kant, 1790) here.</p><p id='c2'>Later (Kant, 1793).</p></body></html>";

    private const string ImportedStyleSource = """
        <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><info><title>BookProof GUI test style</title><id>urn:bookproof:test:gui-style</id></info>
        <citation><layout prefix="«" suffix="»"><text variable="title"/></layout></citation></style>
        """;

    private const string DependentStyleSource = """
        <style xmlns="http://purl.org/net/xbiblio/csl" version="1.0"><info><title>Journal of Tests</title><id>urn:test:journal</id>
        <link href="http://www.zotero.org/styles/apa" rel="independent-parent"/></info></style>
        """;

    /// <summary>
    /// A revision whose two paragraphs carry linked citations of the two Kant editions, recorded as books, saved, with a malformed
    /// draft pending.
    /// </summary>
    private ( StudioWindow Studio, SourceBuffer Draft ) OpenCitationStyleBook()
    {
        BibliographicItem[] records = [ .. CitationLinkRecords.Select( record => record with
        {
            Metadata = record.Metadata with
            {
                Type = "book",
                Language = "de"
            }
        } ) ];
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", CitationStyleBookSource ) );
        var studio = OpenRevision( book );
        studio.Session.ChangeCitations( studio.Session.Project.Citations,
            new()
            {
                Items = [ .. records ],
                Occurrences = [ Cited( "c1", "(Kant, 1790)", 9, records[ 0 ] ), Cited( "c2", "(Kant, 1793)", 6, records[ 1 ] ) ]
            } );
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( draft, "<html><p>" );
        studio.Session.MarkSaved();
        return ( studio, draft );

        CitationOccurrence Cited( string id, string text, int start, BibliographicItem record ) =>
            new( Guid.NewGuid(), CitationOwnership.LinkedExisting, new( "book.xhtml", id, text, start ), [ new( record.Key ) ] );
    }

    private static void SelectCitationStyle( Window dialog, string title )
    {
        var list = Find<ListBox>( dialog, "CitationStyleList" );
        list.SelectedItem = list.Items.Cast<object>().Single( item => item.ToString()!.StartsWith( title, StringComparison.Ordinal ) );
        WaitForUi( () => ViewOf<CitationStyleDialog>( dialog ).Previewing.IsCompleted );
    }

    private static void SelectCitationLocale( Window dialog, string label )
    {
        var locale = Find<ComboBox>( dialog, "CitationStyleLocale" );
        locale.SelectedItem = locale.Items.Cast<object>().Single( item => item.ToString() == label );
        WaitForUi( () => ViewOf<CitationStyleDialog>( dialog ).Previewing.IsCompleted );
    }

    private static string DialogText( Window dialog, string name ) => Find<TextBlock>( dialog, name ).Text ?? "";

    // #392, #648 and #659. A replacement book can keep the same session and the same library.
    // A confirmed dialog still belongs to the revision that supplied its preview.
    private void ReplacedSettingsRevision( string name, Func<StudioWindow, Action> open ) => Test( name,
        () =>
    {
        var studio = OpenRevision( NavigationBook() );
        try
        {
            var session = studio.Session;
            var library = session.Project.Citations;
            var confirm = open( studio );
            var replacement = NavigationBook();
            session.SetBook( BookSide.Revision, replacement );
            var version = session.ChangeVersion;
            Check( ReferenceEquals( session.Project.Citations, library ) );

            confirm();
            Check( ReferenceEquals( replacement, session.Project.After ) );
            Check( ReferenceEquals( session.Project.Citations, library ) );
            Check( session.ChangeVersion == version && session.HistoryCount == 0 );
        }
        finally
        {
            studio.CloseTestSession();
        }
    } );

    private void CitationStyleChecks()
    {
        ReplacedSettingsRevision( "Citation style confirmation cannot edit a replacement revision",
            studio =>
            {
                var ( dialog, command ) = OpenViewDialog<CitationStyleDialog>( studio, "citation-style" );
                SelectCitationStyle( dialog, "IEEE" );
                return () => InvokeTextDialogButton( dialog, ReferenceUiText.CitationStyleUse, command );
            } );

        ReplacedSettingsRevision( "Bibliography settings confirmation cannot edit a replacement revision",
            studio =>
            {
                var ( dialog, command ) = OpenViewDialog<BibliographySettingsDialog>( studio, SettingsCommand );
                Find<TextBox>( dialog, "BibliographySettingsHeading" ).Text = "Izvori";
                Dispatcher.UIThread.RunJobs();
                return () => InvokeTextDialogButton( dialog, ReferenceUiText.BibliographySettingsUse, command );
            } );
        // #392, #648 and #659. Closing while search text is queued must retire both the list
        // update and any preview it would have started on the disposed dialog.
        Test( "A queued citation style search cannot refresh a closed picker",
            () =>
            {
                var ( studio, _ ) = OpenCitationStyleBook();
                var ( dialog, command ) = OpenViewDialog<CitationStyleDialog>( studio, "citation-style" );
                var list = Find<ListBox>( dialog, "CitationStyleList" );
                var count = list.ItemCount;
                var preview = ViewOf<CitationStyleDialog>( dialog ).Previewing;
                Check( count > 1 );
                Find<TextBox>( dialog, "CitationStyleSearch" ).Text = "ieee";
                dialog.Close();
                Pump( command );
                Dispatcher.UIThread.RunJobs();
                Check( list.ItemCount == count && ReferenceEquals( preview, ViewOf<CitationStyleDialog>( dialog ).Previewing ) );
                Check( !studio.Session.Dirty );
                studio.CloseTestSession();
            } );

        // Issue #392 (choose installed CSL styles with searchable labels and preview, locale; persist project style ID/version and
        // locale; queries/preview/cancel leave dirty/history unchanged; native StudioWindow event tests): the References command must
        // preview the book's citations in the selected style and locale and commit only the project setting as one Undo step.
        Test( "Citation style searches bundled styles, previews the book's citations and locale, and Use style saves only the project setting as one Undo step",
            () =>
        {
            var empty = OpenStudio( "edit" );
            Check( empty.SearchCommandsFor( UiText.RibbonCitationStyle ).Single( match => match.Id == "citation-style" ).DisabledReason == ControlsText.OpenARevisionEPUBFirst,
                "The citation style was offered without a revision" );
            empty.CloseTestSession();

            var ( studio, draft ) = OpenCitationStyleBook();
            var book = Snapshot( studio.Session.Project.After! );
            var ( history, library ) = ( studio.Session.HistoryCount, studio.Session.Project.Citations );
            var ( dialog, canceled ) = OpenViewDialog<CitationStyleDialog>( studio, "citation-style" );
            var use = Find<Button>( dialog, "CitationStyleUse" );
            // A project without a setting renders with the bundled default, which the dialog offers as the project style.
            Check( !use.IsEnabled && Find<ListBox>( dialog, "CitationStyleList" ).SelectedItem?.ToString() == UiText.Format( ReferenceUiText.CitationStyleProjectMarker, "BookProof author-date" ),
                "The default style was not preselected as the project style" );
            Find<TextBox>( dialog, "CitationStyleSearch" ).Text = "ieee";
            Dispatcher.UIThread.RunJobs();
            Check( Find<ListBox>( dialog, "CitationStyleList" ).Items.Count == 1, "The search did not narrow the styles to IEEE" );
            SelectCitationStyle( dialog, "IEEE" );
            Check( DialogText( dialog, "CitationStylePreviewCitations" ) == "[1]" + Environment.NewLine + "[2]" &&
                DialogText( dialog, "CitationStylePreviewBibliography" ).StartsWith( "[1]I. Kant, ", StringComparison.Ordinal ) && use.IsEnabled,
                "The IEEE preview did not number the book's citations: " + DialogText( dialog, "CitationStylePreviewCitations" ) );
            Check( DialogText( dialog, "CitationStyleDetails" ).Contains( ReferenceUiText.CitationFormatNumeric, StringComparison.Ordinal ), "The details do not name the numeric format" );
            SelectCitationLocale( dialog, ReferenceUiText.CitationLocaleSerbianLatin );
            InvokeTextDialogButton( dialog, ControlsText.Cancel, canceled );
            Check( ReferenceEquals( studio.Session.Project.Citations, library ) && studio.Session.HistoryCount == history && !studio.Session.Dirty,
                "Previewing and cancelling changed the project" );

            var ( choosing, choose ) = OpenViewDialog<CitationStyleDialog>( studio, "citation-style" );
            SelectCitationStyle( choosing, "IEEE" );
            SelectCitationLocale( choosing, ReferenceUiText.CitationLocaleSerbianLatin );
            InvokeTextDialogButton( choosing, ReferenceUiText.CitationStyleUse, choose );
            var chosen = studio.Session.Project.Citations;
            Check( chosen is { Style: "http://www.zotero.org/styles/ieee", StyleLocale: "sr-Latn-RS", CustomStyle: null, StyleVersion: not null } &&
                   chosen.Occurrences.SequenceEqual( library.Occurrences ) && studio.Session.HistoryCount == history + 1 && studio.Session.Dirty,
                "Use style did not save the style and locale as one step" );
            Check( Preserved( studio.Session.Project.After!, book ) && draft.Draft == "<html><p>" && draft.Error is not null,
                "Choosing a style changed the book or the pending draft" );
            Check( studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.CitationStyleChanged, "IEEE Reference Guide version 11.29.2023" ), "The status did not name the new style" );

            // Book history waits for pending drafts, so the malformed draft is discarded before Undo.
            draft.Discard();
            Execute( studio, "undo" );
            Check( studio.Session.Project.Citations.Style is null && Preserved( studio.Session.Project.After!, book ), "Undo did not restore the previous style setting" );
            studio.CloseTestSession();
        } );

        // Issue #392 (import valid local .csl style; validate dependent styles; invalid file; offline reopen; preview/cancel without
        // changes): a picked CSL file must be checked by the processor in the dialog, a dependent style refused with its parent, and a
        // valid one saved into the project only when chosen.
        Test( "Citation style imports a local CSL file into the project, refuses a dependent style with its parent and keeps the saved choice marked",
            () =>
        {
            var ( studio, _ ) = OpenCitationStyleBook();
            var dependent = Path.Combine( TempDirectory, "journal.csl" );
            var valid = Path.Combine( TempDirectory, "gui-style.csl" );
            File.WriteAllText( dependent, DependentStyleSource );
            File.WriteAllText( valid, ImportedStyleSource );
            var picked = dependent;
            studio.Files.Pick = ( title, patterns ) =>
            {
                Check( title == ReferenceUiText.CitationStyleImport && patterns.SequenceEqual( [ "*.csl" ] ), "The import asked for other files" );
                return Task.FromResult<string?>( picked );
            };
            var ( dialog, importing ) = OpenViewDialog<CitationStyleDialog>( studio, "citation-style" );
            var import = Find<Button>( dialog, "CitationStyleImport" );
            import.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => ViewOf<CitationStyleDialog>( dialog ).Importing.IsCompleted );
            var parent = UiText.Format( ReferenceUiText.CslStyleDependent, "http://www.zotero.org/styles/apa" );
            Check( DialogText( dialog, "CitationStyleProblem" ) == UiText.Format( ReferenceUiText.CitationStyleImportFailed, parent ) && !Find<Button>( dialog, "CitationStyleUse" ).IsEnabled,
                "The dependent style was not refused with its parent: " + DialogText( dialog, "CitationStyleProblem" ) );

            picked = valid;
            import.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => ViewOf<CitationStyleDialog>( dialog ).Importing.IsCompleted && ViewOf<CitationStyleDialog>( dialog ).Previewing.IsCompleted );
            Check( Find<ListBox>( dialog, "CitationStyleList" ).SelectedItem?.ToString() == UiText.Format( ReferenceUiText.CitationStyleImported, "BookProof GUI test style" ) &&
                DialogText( dialog, "CitationStylePreviewCitations" ) == "«Kritik der Urteilskraft»" + Environment.NewLine + "«Kritik der Urteilskraft»" &&
                DialogText( dialog, "CitationStyleProblem" ) == "",
                "The imported style was not selected and previewed: " + DialogText( dialog, "CitationStylePreviewCitations" ) );
            InvokeTextDialogButton( dialog, ReferenceUiText.CitationStyleUse, importing );
            Check( studio.Session.Project.Citations is { Style: "urn:bookproof:test:gui-style", CustomStyle: ImportedStyleSource }, "The imported style was not saved in the project" );

            File.Delete( valid );
            var ( reopened, closing ) = OpenViewDialog<CitationStyleDialog>( studio, "citation-style" );
            WaitForUi( () => ViewOf<CitationStyleDialog>( reopened ).Previewing.IsCompleted );
            Check( Find<ListBox>( reopened, "CitationStyleList" ).SelectedItem?.ToString() == UiText.Format( ReferenceUiText.CitationStyleProjectMarker,
                UiText.Format( ReferenceUiText.CitationStyleImported, "BookProof GUI test style" ) ) && !Find<Button>( reopened, "CitationStyleUse" ).IsEnabled,
                "The saved imported style was not offered as the project style without its file" );
            InvokeTextDialogButton( reopened, ControlsText.Cancel, closing );
            studio.CloseTestSession();
        } );
    }

    // Issue #392 (record relevant native screenshots): the style dialog with the book's citations previewed in a note style, its
    // locale and the processor's findings, in each application theme, so a person can review the list, details and preview layout.
    private void CaptureCitationStyle() => Test( "The citation style dialog with a note style preview and its findings renders in each application theme",
        () =>
    {
        var ( studio, draft ) = OpenCitationStyleBook();
        draft.Discard();
        CaptureDialogInEachTheme<CitationStyleDialog>( studio,
            "citation-style",
            "citation-style",
            dialog =>
        {
            SelectCitationStyle( dialog, "Chicago Manual of Style 18th edition (notes and bibliography)" );
            SelectCitationLocale( dialog, ReferenceUiText.CitationLocaleSerbianLatin );
            Check( DialogText( dialog, "CitationStylePreviewCitations" ).Length > 0 && DialogText( dialog, "CitationStyleFindings" ).Length > 0,
                "The capture's preview or findings are empty" );
        } );
    } );

    // Issue #392 (record relevant native screenshots), shared with #393: opens a command's dialog in each capture theme, lets
    // prepare fill it, records it in the capture report and cancels it, then closes the session.
    private void CaptureDialogInEachTheme<T>( StudioWindow studio, string command, string name, Action<Window> prepare ) where T : DialogView
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Dialog captures need a capture report." );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( dialog, closing ) = OpenViewDialog<T>( studio, command );
            prepare( dialog );
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            report.Add( dialog, name + "-" + theme, "popup-or-dialog", theme );
            InvokeTextDialogButton( dialog, ControlsText.Cancel, closing );
        }
        studio.CloseTestSession();
    }
}
