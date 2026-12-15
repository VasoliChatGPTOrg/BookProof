using Vipl.BookProof.App.Dialogs.References;
using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string SettingsCommand = "bibliography-settings";

    /// <summary>Opens Bibliography settings, fills the heading, level and placement, and uses them through the dialog's own button.</summary>
    private static void UseBibliographySettings( StudioWindow studio, string heading, int level, BibliographyPlacement placement )
    {
        var ( dialog, confirming ) = OpenTextDialog<BibliographySettingsDialog>( studio, SettingsCommand );
        FillBibliographySettings( dialog, heading, level, placement );
        InvokeTextDialogButton( dialog, ReferenceUiText.BibliographySettingsUse, confirming );
    }

    private static void FillBibliographySettings( BibliographySettingsDialog dialog, string heading, int level, BibliographyPlacement placement )
    {
        Find<TextBox>( dialog, "BibliographySettingsHeading" ).Text = heading;
        SelectSettingsOption( dialog, "BibliographySettingsLevel", UiText.Format( ReferenceUiText.BibliographyHeadingLevelOption, level ) );
        SelectSettingsOption( dialog, "BibliographySettingsPlacement", placement switch
        {
            BibliographyPlacement.EndOfBook => ReferenceUiText.BibliographyPlacementEndOfBook,
            BibliographyPlacement.OwnDocument => ReferenceUiText.BibliographyPlacementOwnDocument,
            _ => ReferenceUiText.BibliographyPlacementCaret
        } );
        Dispatcher.UIThread.RunJobs();
    }

    private static void SelectSettingsOption( Window dialog, string name, string label )
    {
        var choice = Find<ComboBox>( dialog, name );
        choice.SelectedItem = choice.Items.Cast<object>().Single( item => item.ToString() == label );
    }

    /// <summary>The heading, level and placement the settings dialog shows, as the reader sees them.</summary>
    private static ( string? Heading, string? Level, string? Placement ) ShownSettings( BibliographySettingsDialog dialog ) =>
        ( Find<TextBox>( dialog, "BibliographySettingsHeading" ).Text, Find<ComboBox>( dialog, "BibliographySettingsLevel" ).SelectedItem?.ToString(),
            Find<ComboBox>( dialog, "BibliographySettingsPlacement" ).SelectedItem?.ToString() );

    /// <summary>The path of the last spine document the revision can edit, where the end of the book is.</summary>
    private static string LastEditableDocument( Book revision ) => revision.Documents.Last( document => revision.CanEditSource( document.Path ) ).Path;

    private void BibliographySettingsChecks()
    {
        // Issue #393 (native References, Edit and Reading integration): the actual insertion command creates the chapter,
        // and the contents control can open it from both workspaces without changing the generated material.
        Test( "The bibliography generated in References opens from the native contents in Edit and Reading",
            () =>
            {
                const string heading = "Literatura za čitanje";
                var ( studio, original, originalBytes ) = OpenBibliographyBook();
                var source = studio.Session.Project.After!;
                var navigation = source.GetDocumentSource( "nav.xhtml" ).Replace( "<nav id='contents'>",
                    "<nav id='contents' xmlns:epub='http://www.idpf.org/2007/ops' epub:type='toc'>", StringComparison.Ordinal );
                Pump( source.ReplaceDocumentSourceAsync( "nav.xhtml", navigation ) );
                Execute( studio, "workspace-references" );
                UseBibliographySettings( studio, heading, 2, BibliographyPlacement.OwnDocument );
                var ( preview, inserting ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
                InvokeTextDialogButton( preview, ReferenceUiText.BibliographyInsert, inserting );
                var revision = studio.Session.Project.After!;
                var path = BibliographyGeneration.GeneratedIn( revision ) ?? throw new CheckFailedException( studio.GlobalStatus.Text ?? "No bibliography was generated" );
                var history = studio.Session.HistoryCount;
                var bytes = Snapshot( revision );

                foreach ( var ( command, workspace ) in new[]
                {
                    ( "workspace-edit", WorkspaceKind.Edit ), ( "workspace-reading", WorkspaceKind.Reading )
                } )
                {
                    Execute( studio, command );
                    studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
                    // Issue #393: refresh the contents after staging the source switch, as regular source navigation does.
                    Pump( studio.RefreshLiveAsync() );
                    Execute( studio, "book-contents" );
                    var list = Find<ListBox>( studio, "StudioContentsList" );
                    var entry = list.Items.OfType<ListBoxItem>().Single( row => row.Tag is ContentsTarget target && target.Label == heading );
                    Check( entry.Tag is ContentsTarget target && target.Location.Path == path && target.Location.Side == BookSide.Revision,
                        "The bibliography contents entry did not point to its revision chapter" );
                    Check( !ReferenceEquals( list.SelectedItem, entry ), "The contents already marked the bibliography while the source chapter was active" );
                    list.SelectedItem = entry;
                    // The active path changes before the contents list rebuilds. Require the refreshed bibliography row as well.
                    WaitForUi( () => studio.State.ActivePath == path && list.SelectedItem is ListBoxItem { Tag: ContentsTarget marked } refreshed &&
                                      !ReferenceEquals( refreshed, entry ) && marked.Location.Path == path );
                    Check( studio.State.ActiveWorkspace == workspace && studio.State.ActiveSide == BookSide.Revision && ReferenceEquals( revision, studio.Session.Project.After ),
                        "Opening the bibliography from contents did not stay in the selected workspace and revision" );
                }

                Check( studio.Session.HistoryCount == history && !studio.Session.HasDrafts && Preserved( revision, bytes ) && Preserved( original, originalBytes ),
                    "Navigating to the bibliography changed the books, history or drafts" );
                studio.CloseTestSession();
            } );

        // Issue #393: end-of-book placement uses pending drafts for both the existing section and the cited records.
        // Cancel keeps the drafts and committed chapters separate.
        Test( "Bibliography placement previews the remaining citations after drafts remove the old section and a citation",
            () =>
            {
                var ( studio, _, _ ) = OpenBibliographyBook();
                UseBibliographySettings( studio, "Stari izvori", 2, BibliographyPlacement.EndOfBook );
                var ( first, placing ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
                InvokeTextDialogButton( first, ReferenceUiText.BibliographyInsert, placing );

                var session = studio.Session;
                var revision = session.Project.After!;
                var path = BibliographyGeneration.GeneratedIn( revision ) ?? throw new CheckFailedException( "The original bibliography was not placed" );
                var source = revision.GetDocumentSource( path );
                const string closingTag = "</section>";
                var start = source.IndexOf( "<section id=\"bibliography\"", StringComparison.Ordinal );
                var end = source.IndexOf( closingTag, start, StringComparison.Ordinal ) + closingTag.Length;
                var draft = source.Remove( start, end - start );
                var buffer = session.Open( BookSide.Revision, path );
                session.UpdateDraft( buffer, draft );
                var citations = session.Open( BookSide.Revision, "book.xhtml" );
                const string removedCitation = "<p id='c2'>Later (Kant, 1793).</p>";
                Check( citations.Draft.Contains( removedCitation, StringComparison.Ordinal ), "The citation to remove was missing from the fixture" );
                var citationDraft = citations.Draft.Replace( removedCitation, "", StringComparison.Ordinal );
                session.UpdateDraft( citations, citationDraft );
                var history = session.HistoryCount;

                var ( preview, closing ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
                // Issue #393: the deleted anchor remains in the library as one unresolved citation, separate from the preview entries.
                var summary = UiText.Format( ReferenceUiText.BibliographySummary, 1, 1 ) + Environment.NewLine + UiText.Format( ReferenceUiText.CitationsLeftOut, 1 );
                Check( DialogText( preview, "BibliographySummary" ) == summary,
                    "The preview retained a record whose only citation was removed by a draft" );
                InvokeTextDialogButton( preview, ControlsText.Cancel, closing );
                Check( session.HistoryCount == history && buffer is { Modified: true, Error: null } && citations.Draft == citationDraft &&
                       buffer.Draft == ( ReferenceEquals( buffer, citations ) ? citationDraft : draft ) &&
                       session.Project.After!.GetDocumentSource( path ) == source,
                    "Cancelling the replacement changed the draft or committed bibliography" );
                var ( replacement, confirming ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
                Find<TextBox>( replacement, "BibliographyHeading" ).Text = "Novi izvori";
                InvokeTextDialogButton( replacement, ReferenceUiText.BibliographyInsert, confirming );
                var placed = session.Project.After!.GetDocumentSource( path );
                Check( placed.Contains( "<h2>Novi izvori</h2>", StringComparison.Ordinal ) && !placed.Contains( "Stari izvori", StringComparison.Ordinal ) &&
                       placed.Contains( "1790", StringComparison.Ordinal ) && !placed.Contains( "1793", StringComparison.Ordinal ) && !session.HasDrafts &&
                       BibliographyGeneration.GeneratedIn( session.Project.After! ) == path,
                    "Placement did not apply the draft removal and insert the replacement" );
                studio.CloseTestSession();
            } );

        // Issue #393 (optional uncited explicitly included records, cancel and actual References ribbon integration):
        // the native dialog saves the selection only on confirmation, and the insertion preview reads that selection.
        Test( "Bibliography settings explicitly include an uncited project record in the insertion preview",
            () =>
        {
            var ( studio, _, _, revision, library, history ) = OpenBibliographyBaseline();
            BibliographicItem extra = new( new( "bibtex", "source.bib", "extra" ), new()
            {
                Type = "book",
                Title = "Necitirani rukopis"
            } );
            studio.Session.ChangeCitations( library, library with
            {
                Items = library.Items.Add( extra )
            } );
            Execute( studio, "workspace-references" );
            var ( dialog, saving ) = OpenTextDialog<BibliographySettingsDialog>( studio, SettingsCommand );
            var choices = Find<ListBox>( dialog, "BibliographySettingsAdditionalItems" );
            Check( choices.SelectedItems?.Count == 0, "Uncited records were selected by default" );
            choices.SelectedItems!.Add( choices.Items.OfType<ViewChoice<BibliographicKey>>().Single( row => row.Value == extra.Key ) );
            InvokeTextDialogButton( dialog, ReferenceUiText.BibliographySettingsUse, saving );
            Check( studio.Session.Project.Citations.Bibliography?.AdditionalItems.SequenceEqual( [ extra.Key ] ) == true &&
                studio.Session.HistoryCount == history + 2 && Preserved( studio.Session.Project.After!, revision ),
                "Saving the selection did not keep only the chosen record and leave the book intact" );
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            var ( preview, closing ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            Check( DialogText( preview, "BibliographyEntries" ).Contains( "Necitirani rukopis", StringComparison.Ordinal ) &&
                DialogText( preview, "BibliographySummary" ) == UiText.Format( ReferenceUiText.BibliographySummary, 3, 2 ),
                "Insert did not preview the extra record with the two cited records" );
            InvokeTextDialogButton( preview, ControlsText.Cancel, closing );
            Check( Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history + 2, "Cancelling changed the book or history" );
            studio.CloseTestSession();
        } );

        // Issue #392 (Bibliography → Settings with heading and placement; stable command ID in the inherited References ribbon and the
        // References/Research workspace; project settings persist across workspaces and reopening; preview/cancel leave dirty/history
        // unchanged; one undoable operation; native StudioWindow event tests): the command must preview the heading and placement, change
        // nothing on Cancel, save only the library setting as one Undo step, and keep it through a workspace switch and a reopen.
        Test( "Bibliography settings previews the heading and placement, Cancel changes nothing, Use saves one Undo step that survives a workspace switch and a reopen",
            () =>
        {
            var empty = OpenStudio( "edit" );
            Check( empty.SearchCommandsFor( UiText.RibbonBibliographySettings ).Single( match => match.Id == SettingsCommand ).DisabledReason == UiText.OpenARevisionEPUBFirst,
                "Bibliography settings was offered without a revision" );
            empty.CloseTestSession();

            var ( studio, original, originalBytes, revision, library, history ) = OpenBibliographyBaseline();
            var ( dialog, cancelling ) = OpenTextDialog<BibliographySettingsDialog>( studio, SettingsCommand );
            Check( ShownSettings( dialog ) == ( ReferenceUiText.BibliographyDefaultHeading, UiText.Format( ReferenceUiText.BibliographyHeadingLevelOption, 2 ), ReferenceUiText.BibliographyPlacementCaret ),
                "The dialog did not start from the default settings" );
            Check( DialogText( dialog, "BibliographySettingsFormat" ).Contains( ReferenceUiText.BibliographySettingsInTextStyle, StringComparison.Ordinal ),
                "The dialog did not name the in-text format of the APA project style" );
            FillBibliographySettings( dialog, "Izvori", 3, BibliographyPlacement.OwnDocument );
            Check( DialogText( dialog, "BibliographySettingsPreview" ) == "<h3>Izvori</h3>" + Environment.NewLine +
                   UiText.Format( ReferenceUiText.BibliographySettingsPreviewPlacement, ReferenceUiText.BibliographyPlacementOwnDocument ),
                "The preview did not show the heading markup and placement: " + DialogText( dialog, "BibliographySettingsPreview" ) );
            Find<TextBox>( dialog, "BibliographySettingsHeading" ).Text = "  ";
            Dispatcher.UIThread.RunJobs();
            Check( !Find<Button>( dialog, "BibliographySettingsUse" ).IsEnabled, "A blank heading could be used" );
            InvokeTextDialogButton( dialog, ControlsText.Cancel, cancelling );
            Check( ReferenceEquals( studio.Session.Project.Citations, library ) && studio.Session.HistoryCount == history && !studio.Session.Dirty,
                "Previewing and cancelling changed the project" );

            UseBibliographySettings( studio, "Izvori", 3, BibliographyPlacement.EndOfBook );
            BibliographySettings saved = new( "Izvori", 3, BibliographyPlacement.EndOfBook );
            Check( studio.Session.Project.Citations.Bibliography == saved && studio.Session.Project.Citations.Style == library.Style &&
                   studio.Session.Project.Citations.Occurrences.SequenceEqual( library.Occurrences ) && studio.Session.HistoryCount == history + 1 && studio.Session.Dirty &&
                   studio.GlobalStatus.Text == ReferenceUiText.BibliographySettingsChanged,
                "Use settings did not save only the settings as one step" );
            Check( Preserved( studio.Session.Project.After!, revision ) && Preserved( original, originalBytes ), "Saving the settings changed a book" );

            Execute( studio, "undo" );
            Check( studio.Session.Project.Citations.Bibliography is null, "Undo did not restore the default settings" );
            Execute( studio, "redo" );
            Check( studio.Session.Project.Citations.Bibliography == saved, "Redo did not restore the saved settings" );

            // The References workspace shows the References ribbon first; the same command there reads the same project setting.
            Execute( studio, "workspace-references" );
            var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
            Check( studio.State.ActiveWorkspace == WorkspaceKind.References &&
                   studio.Commands[ SettingsCommand ].Any( control => control.GetVisualAncestors().Contains( references ) ),
                "The References workspace does not offer Bibliography settings" );
            ExpectShownSettings( studio, saved, "after switching to the References workspace" );
            Execute( studio, "workspace-edit" );
            ExpectShownSettings( studio, saved, "after switching back to Edit" );

            ReopenProject( studio, "bibliography-settings.bookproof" );
            Check( studio.Session.Project.Citations.Bibliography == saved, "The settings did not survive a reopen" );
            ExpectShownSettings( studio, saved, "after reopening the project" );
            studio.CloseTestSession();
        } );

        // Issue #392 (Insert and Refresh use the settings; bibliography heading and placement; one undoable operation; preserve original
        // bytes; native StudioWindow event tests): Insert bibliography must start from the saved heading and write it at the saved
        // level, at the caret or at the end of the book without a caret, and Refresh must write a changed saved heading into the
        // generated bibliography.
        Test( "Insert bibliography uses the saved heading, level and placement, and Refresh writes the changed saved heading into it",
            () =>
        {
            var ( studio, original, originalBytes ) = OpenBibliographyBook();
            UseBibliographySettings( studio, "Izvori", 3, BibliographyPlacement.Caret );
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var ( atCaret, inserting ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            Check( Find<TextBox>( atCaret, "BibliographyHeading" ).Text == "Izvori", "The insert dialog did not start from the saved heading" );
            InvokeTextDialogButton( atCaret, ReferenceUiText.BibliographyInsert, inserting );
            Check( buffer.Draft.Contains( "<h3>Izvori</h3>", StringComparison.Ordinal ) && buffer.Draft.IndexOf( "<section", StringComparison.Ordinal ) < buffer.Draft.IndexOf( "<p id='c2'>", StringComparison.Ordinal ),
                "The bibliography was not inserted at the caret with the saved heading and level" );
            buffer.Discard();

            // At the end of the book the command needs no caret: it is offered from the read-only Original as well.
            UseBibliographySettings( studio, "Izvori", 3, BibliographyPlacement.EndOfBook );
            PlaceCodeCaret( studio, BookSide.Original, "book.xhtml", "<body>", 0 );
            Check( BibliographyRefusal( studio ) is null, "Insert bibliography at the end of the book was refused: " + BibliographyRefusal( studio ) );
            var history = studio.Session.HistoryCount;
            var last = LastEditableDocument( studio.Session.Project.After! );
            var ( atEnd, placing ) = OpenTextDialog<BibliographyDialog>( studio, "insert-bibliography" );
            Check( DialogText( atEnd, "BibliographyIntro" ).Contains( last, StringComparison.Ordinal ), "The dialog did not name the last document" );
            InvokeTextDialogButton( atEnd, ReferenceUiText.BibliographyInsert, placing );
            var placed = studio.Session.Project.After!.GetDocumentSource( last );
            Check( BibliographyGeneration.GeneratedIn( studio.Session.Project.After! ) == last && placed.Contains( "<h3>Izvori</h3>", StringComparison.Ordinal ) &&
                   studio.Session.HistoryCount == history + 1 && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.BibliographyPlaced, 2, last ) && Preserved( original, originalBytes ),
                "The bibliography was not placed at the end of the book as one step: " + studio.GlobalStatus.Text );

            // Refresh writes a heading saved later into the generated bibliography, previewed as its own change.
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "<p id='c2'>", 0 );
            UseBibliographySettings( studio, "Literatura i izvori", 2, BibliographyPlacement.EndOfBook );
            var plan = CitationRefresh.Prepare( studio.Session.Project.Citations, studio.Session.Project.After! );
            var heading = plan.Changes.Single( change => change.Target == CitationRefreshTarget.BibliographyHeading );
            var ( refresh, applying ) = OpenTextDialog<CitationRefreshDialog>( studio, "refresh-citations" );
            Check( RefreshChangeTexts( refresh ).Contains( CitationRefreshDialog.ChangeText( heading ) ) && heading.After == "h2 · Literatura i izvori",
                "Refresh did not preview the saved heading" );
            InvokeTextDialogButton( refresh, ReferenceUiText.RefreshCitationsApply, applying );
            var refreshed = studio.Session.Project.After!.GetDocumentSource( last );
            Check( refreshed.Contains( "<h2>Literatura i izvori</h2>", StringComparison.Ordinal ) && !refreshed.Contains( "<h3>Izvori</h3>", StringComparison.Ordinal ),
                "Refresh did not write the saved heading and level: " + studio.GlobalStatus.Text );

            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( last ) == placed, "One Undo did not restore the heading before the refresh" );
            studio.CloseTestSession();
        } );
    }

    /// <summary>Opens Bibliography settings, checks that it shows <paramref name="saved"/>, and cancels.</summary>
    private static void ExpectShownSettings( StudioWindow studio, BibliographySettings saved, string when )
    {
        var ( dialog, closing ) = OpenTextDialog<BibliographySettingsDialog>( studio, SettingsCommand );
        Check( ShownSettings( dialog ) == ( saved.Heading, UiText.Format( ReferenceUiText.BibliographyHeadingLevelOption, saved.HeadingLevel ), ReferenceUiText.BibliographyPlacementEndOfBook ),
            "The dialog did not show the saved settings " + when );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, closing );
    }

    // Issue #392 (record relevant native screenshots): the settings dialog with a saved heading, level and placement previewed and the
    // note format of the Chicago notes style, in each application theme, so a person can review the form and its preview.
    private void CaptureBibliographySettings() => Test( "The bibliography settings dialog with its preview and the style's citation format renders in each application theme",
        () =>
    {
        var ( studio, _, _ ) = OpenBibliographyBook( chooseStyle: false );
        var library = studio.Session.Project.Citations;
        studio.Session.ChangeCitations( library, CitationStyleCatalog.Choose( library,
            new( CitationStyleCatalog.Bundled.Single( style => style.Id == "http://www.zotero.org/styles/chicago-notes-bibliography" ), "sr-Latn-RS" ) ) );
        CaptureDialogInEachTheme<BibliographySettingsDialog>( studio,
            SettingsCommand,
            "bibliography-settings",
            dialog =>
        {
            FillBibliographySettings( dialog, "Literatura i izvori", 2, BibliographyPlacement.OwnDocument );
            Check( DialogText( dialog, "BibliographySettingsFormat" ).Contains( ReferenceUiText.BibliographySettingsNoteStyle, StringComparison.Ordinal ),
                "The capture does not name the note format" );
        } );
    } );
}
