using Avalonia.Automation;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Proofing.Localization;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Opens a revision with its two ligature findings, places the caret on the first and shows the proofing issues panel.
    private ( StudioWindow Studio, TextEditor Editor, ListBox List ) OpenProofingIssues( string source )
    {
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        Check( ReadProofingCandidates( studio ).Length == 2 );
        Execute( studio, "panel-issues" );
        return ( studio, editor, Find<ListBox>( studio, "StudioProofingIssues" ) );
    }

    // Issue #330 (panel-issues): the proofing issues list docks, floats and hides on its own while it keeps its selection
    // and the editor caret, and the project restores its floating layout (722dcf47). Issue #367 gave each finding a menu
    // that offers the panel's commands with their current state (de454a5f).
    private void CheckProofingIssuesPanel()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>ﬀ and ﬃ.</p></body></html>";
        var ( studio, editor, list ) = OpenProofingIssues( source );
        var dock = studio.ToolDock!;
        list.SelectedIndex = 1;
        var choice = list.SelectedItem;
        var start = editor.CaretOffset;
        Pump( studio.ChangeToolDockAsync( "float", "issues" ) );
        Check( dock.FloatingWindow( "issues" )!.GetVisualDescendants().Contains( list ) && list.SelectedItem == choice );
        Execute( studio, "panel-issues" );
        Check( dock.IsHidden( "issues" ) && list.SelectedItem == choice && editor.CaretOffset == start );
        Execute( studio, "panel-issues" );
        Check( !dock.IsHidden( "issues" ) && list.SelectedItem == choice );
        // The finding's own menu offers the panel's commands for the selected finding and runs them.
        var menu = RequestedMenu( list );
        string?[] offered = [ .. menu.Items.Select( item => ( item as MenuItem )?.Tag as string ) ];
        Check( offered.SequenceEqual( [ "proof-issue-reveal", "replace-proof-issue", "ignore-once", "ignore-all", null, "add-project-word", "add-personal-word" ] )
            && menu.Items.OfType<MenuItem>().All( item => item.IsEnabled == studio.CommandUnavailable( ( string ) item.Tag! ) is null && item.Header is string { Length: > 0 } ),
            "The finding menu does not offer the proofing commands with their state: " + string.Join( "; ", offered ) );
        menu.Items.OfType<MenuItem>().First().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Pump( studio.CommandTask );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "ﬃ", studio.GlobalStatus.Text ?? "" );
        Check( !studio.Session.HasDrafts );

        Pump( studio.ChangeToolDockAsync( "float", "issues" ) );
        Check( dock.IsFloating( "issues" ) && list.SelectedItem == choice );
        var path = Path.Combine( TempDirectory, "proofing-panel.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        Check( studio.ToolDock!.IsFloating( "issues" ) );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
    }

    // Issue #464: the findings table is searchable, previous and next move within what it shows, and the selected finding
    // shows its exact range with its context. Search also matches the displayed severity, category and source location.
    // Searching never changes the book or the editor's position.
    private void CheckProofingIssueSearch()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>\n<p>ﬀ and ﬃ.</p></body></html>";
        var ( studio, _, list ) = OpenProofingIssues( source );
        var search = Find<TextBox>( studio, "StudioProofingIssueSearch" );
        list.SelectedIndex = 0;

        // #661 and #464. Refresh the feature's own counter after the filter invalidates the active command target.
        var counter = Find<TextBlock>( studio, "StudioProofingIssueCount" );
        Check( counter.Text == UiText.Format( ReviewText.ChangeIndexTotal, 1, 2 ) );
        search.Text = "ﬃ";
        Check( counter.Text == UiText.Format( ReviewText.ChangeIndexTotal, 0, 1 ) );
        Check( list is { ItemCount: 1, SelectedIndex: - 1 } && studio.CommandUnavailable( "replace-proof-issue" ) is not null,
            "The search did not hide the other finding or left the hidden finding active" );

        // Issue #464 (touch activation): dispatch the double-tap on the row itself so headless click timing cannot change the gesture.
        list.SelectedIndex = 0;
        studio.UpdateLayout();
        var row = list.ContainerFromIndex( 0 ) ?? throw new CheckFailedException( "The remaining proofing finding has no displayed row" );
        var handled = DoubleTapFinding( studio, row );
        Pump( () => studio.CommandTask );
        Check( handled && list.SelectedIndex == 0 && CurrentEditor().SelectedText == "ﬃ", "Double-tap did not reveal the touched row" );

        Execute( studio, "proof-issue-next" );
        Execute( studio, "proof-issue-next" );
        Check( list.SelectedIndex == 0 && CurrentEditor().SelectedText == "ﬃ",
            "Next left the filtered findings: " + studio.GlobalStatus.Text );
        var detail = Find<TextBlock>( studio, "StudioProofingIssueDetail" ).Text ?? "";
        var offset = source.IndexOf( 'ﬃ' );
        Check( detail.Contains( "ﬀ and [ﬃ].", StringComparison.Ordinal )
            && detail.Contains( UiText.Format( ProofingText.ProofingIssueLine, 2, offset - source.IndexOf( '\n' ) ), StringComparison.Ordinal ),
            "The selected finding did not show its context, line and column: " + detail );

        search.Text = FindingsText.SuggestionLabel;
        Check( list.ItemCount == 2, "The search did not match the displayed severity" );
        search.Text = ProofingText.TypographyGroup;
        Check( list.ItemCount == 2, "The search did not match the displayed category" );
        search.Text = UiText.Format( ProofingText.ProofingFindingLocation, "book.xhtml", offset );
        Check( list.ItemCount == 1, "The search did not match the displayed location" );
        search.Text = "missing";
        Check( list.ItemCount == 0, "A search that matches nothing still listed findings" );
        search.Text = "";
        Check( list.ItemCount == 2 && CurrentEditor().Document.Text == source && !studio.Session.HasDrafts, "Clearing the search did not restore every finding" );

        // Issue #602: Review and Structure share one result, with independent category and text filters.
        var snapshot = studio.Findings.Current( studio.Session, FindingSource.Proofing );
        Execute( studio, "workspace-review" );
        search.Text = "ﬀ";
        Execute( studio, "proof-filter-spelling" );
        Check( list.ItemCount == 0, "The spelling filter included typography findings" );

        Execute( studio, "workspace-structure" );
        Check( string.IsNullOrEmpty( search.Text ) && list.ItemCount == 2, "Structure inherited the Review filters" );
        search.Text = "ﬃ";
        list.SelectedIndex = 0;
        Execute( studio, "workspace-review" );
        Check( search.Text == "ﬀ" && list.ItemCount == 0 && list.SelectedIndex == - 1,
            "Review did not restore both filters or kept Structure's selection" );
        Execute( studio, "proof-filter-all" );
        Check( list.ItemCount == 1, "Clearing the category did not keep the Review search" );
        Execute( studio, "workspace-structure" );
        Check( search.Text == "ﬃ" && list.ItemCount == 1 && list.SelectedIndex == - 1 &&
            ReferenceEquals( studio.Findings.Current( studio.Session, FindingSource.Proofing ), snapshot ),
            "Structure did not restore its search of the shared proofing result" );
        studio.CloseTestSession();
        return;

        // Issue #464: revealing a finding refreshes the pane. Check the editor that is currently attached.
        TextEditor CurrentEditor() => studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
    }

    // Issue #464 (a status for accepted and ignored findings, which gives the Unresolved filter its meaning): the table keeps
    // a finding that was ignored or accepted, with its status, until the next check, so the reader sees what was decided;
    // corrections refuse it, previous and next skip it, going to an accepted finding shows its correction, and the
    // Unresolved filter hides both. Search finds either result by its localized status. One Undo restores the book.
    private void CheckProofingFindingStatus()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>"
            + "<p>ﬀ opens the paragraph, which closes with ﬃ.</p></body></html>";
        var ( studio, _, list ) = OpenProofingIssues( source );
        list.SelectedIndex = 0;
        Execute( studio, "ignore-once" );
        Check( list.ItemCount == 2 && Row( 0 ).StartsWith( ProofingText.ProofingStatusIgnored, StringComparison.Ordinal )
            && Row( 1 ).StartsWith( ProofingText.RibbonUnresolved, StringComparison.Ordinal ),
            "The ignored finding was not listed with its status: " + Row( 0 ) );
        list.SelectedIndex = 0;
        Check( studio.CommandUnavailable( "replace-proof-issue" ) == UiText.ProofingFindingResolved && studio.CommandUnavailable( "ignore-once" ) == UiText.ProofingFindingResolved
            && studio.CommandUnavailable( "proof-issue-reveal" ) is null, "An ignored finding was still offered for correction" );

        Execute( studio, "proof-issue-next" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( list.SelectedIndex == 1 && editor.SelectedText == "ﬃ", "Next did not skip the ignored finding: " + studio.GlobalStatus.Text );
        var ( dialog, command ) = OpenViewDialog<ConfirmationDialog>( studio, "replace-proof-issue" );
        InvokeTextDialogButton( dialog, ControlsText.Apply, command );
        var corrected = source.Replace( "ﬃ", "ffi", StringComparison.Ordinal );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == corrected );
        Check( list.ItemCount == 2 && Row( 0 ).StartsWith( ProofingText.ProofingStatusIgnored, StringComparison.Ordinal )
            && Row( 1 ).StartsWith( ProofingText.ProofingStatusAccepted, StringComparison.Ordinal ),
            "The accepted finding was not listed with its status: " + Row( 1 ) );

        // Issue #464 (keyboard and exact navigation): Enter on an accepted row reveals its correction without editing.
        list.SelectedIndex = 1;
        Check( ( Find<TextBlock>( studio, "StudioProofingIssueDetail" ).Text ?? "" ).Contains( "closes with [ffi].", StringComparison.Ordinal ),
            "The accepted finding did not show its correction" );
        var history = studio.Session.HistoryCount;
        editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Select( 0, 0 );
        // Issue #464: the apply-drafts shortcut is a workspace command, even with a proofing row selected.
        list.RaiseEvent( new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Enter,
            KeyModifiers = CommandKeyModifiers
        } );
        Pump( () => studio.CommandTask );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionLength == 0 && studio.Session.HistoryCount == history, "Modified Enter opened the proofing range" );
        var enter = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Enter
        };
        list.RaiseEvent( enter );
        Pump( () => studio.CommandTask );
        Check( enter.Handled && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "ffi" && studio.Session.HistoryCount == history,
            "Enter did not reveal the accepted finding's correction without editing" );
        Execute( studio, "proof-issue-next" );
        Check( studio.GlobalStatus.Text == ProofingText.ProofingFilterEmpty && list.SelectedIndex == 1, "Next moved to a resolved finding" );

        // Issue #464: filtering keeps an accepted row selected while it is visible, and discards the selection when hidden.
        var search = Find<TextBox>( studio, "StudioProofingIssueSearch" );
        search.Text = ProofingText.ProofingStatusAccepted;
        Check( list is { ItemCount: 1, SelectedIndex: 0 } && studio.CommandUnavailable( "proof-issue-reveal" ) is null &&
               studio.CommandUnavailable( "replace-proof-issue" ) == UiText.ProofingFindingResolved,
            "Searching for the selected accepted finding cleared it or allowed a correction" );
        search.Text = "";
        Execute( studio, "proof-filter-unresolved" );
        Check( list is { ItemCount: 0, SelectedIndex: - 1 } && studio.CommandUnavailable( "proof-issue-reveal" ) is not null,
            "The Unresolved filter listed resolved findings or kept their selection actionable" );
        Execute( studio, "proof-filter-all" );
        Check( list is { ItemCount: 2, SelectedIndex: - 1 }, "Clearing the filter reactivated a hidden finding" );
        search.Text = ProofingText.ProofingStatusIgnored;
        Check( list.ItemCount == 1 && Row( 0 ).StartsWith( ProofingText.ProofingStatusIgnored, StringComparison.Ordinal ) );
        search.Text = ProofingText.ProofingStatusAccepted;
        Check( list.ItemCount == 1 && Row( 0 ).StartsWith( ProofingText.ProofingStatusAccepted, StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
        return;

        string Row( int index ) => list.Items[ index ]?.ToString() ?? "";
    }

    // Issue #464 (marking no-reference proofing; a read-only guard on replace and ignore): proofing reads the revision alone
    // and says so even beside an original, and while the read-only original is the active pane, corrections and ignores are
    // refused until going to the finding opens it in the revision. Neither book changes.
    private void CheckProofingReadOnlyReference()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>ﬀ and ﬃ.</p></body></html>";
        var revision = Sample( "revision.epub" );
        Pump( revision.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var studio = OpenBooks( Sample( "original.html" ), revision );
        var original = studio.Session.Project.Before!;
        var originalBytes = Snapshot( original );
        var findings = ReadProofingCandidates( studio );
        Check( findings.Length == 2 && findings.All( finding => finding.Path == "book.xhtml" ), "Proofing did not check the revision alone" );
        Execute( studio, "panel-issues", "proof-issue-next" );
        Check( Find<TextBlock>( studio, "StudioProofingIssueBasis" ).Text == UiText.Format( ProofingText.ProofingNoReferenceBasis, ControlsText.RibbonEntireBook ),
            "The panel did not mark its findings as single-book proofing" );

        studio.State.ActiveSide = BookSide.Original;
        studio.State.ActivePath = original.Documents[ 0 ].Path;
        string[] corrections = [ "replace-proof-issue", "replace-all-proof", "replace-listed-proof", "ignore-once", "ignore-all" ];
        Check( corrections.All( id => studio.CommandUnavailable( id ) == UiText.ProofingReadOnlyPane ) && studio.CommandUnavailable( "proof-issue-reveal" ) is null,
            "A correction was offered while the read-only original was the active pane" );
        Execute( studio, "replace-proof-issue", "ignore-once" );
        Check( studio.GlobalStatus.Text == UiText.ProofingReadOnlyPane && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source
            && Find<ListBox>( studio, "StudioProofingIssues" ).ItemCount == 2,
            "A refused correction changed the book or the findings" );

        Execute( studio, "proof-issue-reveal" );
        Check( studio.State.ActiveSide == BookSide.Revision && studio.CommandUnavailable( "replace-proof-issue" ) is null,
            "Going to the finding did not open it in the revision for correction" );
        Check( Preserved( studio.Session.Project.Before!, originalBytes ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
    }

    // Issue #464 (one table across validation and proofing with severity, category and status columns): the Problems panel
    // and the proofing issues panel list their findings in the same findings table. In the wide Problems dock the header
    // names the three columns and every row lines them up under it; the narrow proofing dock, too narrow for the columns side
    // by side, hides the header and shows each row's three values on one line, "Severity · Category · Status" (the owner's
    // narrow-dock decision). Every row's accessible name reads the three values first. A validation row turns stale with a draft and keeps its selection; a proofing row's status follows Ignore. Neither book
    // nor draft changes, and each panel keeps its own commands.
    private void CheckSharedFindingsTable()
    {
        var ( validation, analysis ) = ShowInspectingStudio();
        var book = LoadSecondChapterProblems( validation, "<p id='twice'>One</p><p id='twice' style='color:red'>Two</p>" );
        var bytes = Snapshot( book );
        Execute( validation, "validation", "focus-validation" );
        var problems = Find<ListBox>( validation, "StudioProblems" );
        CheckFindingsTable( validation, problems, false, item => Expected( ( InspectionRow ) item, FindingsText.FindingStatusCurrent ) );
        Check( problems.ItemCount == analysis.Validation.Issues.Length, "The Problems table did not list every validation finding" );
        problems.SelectedIndex = 1;
        var selected = problems.SelectedItem;
        var ( buffer, pending ) = AppendPendingDraft( validation, "<!-- pending findings table draft -->" );
        CheckFindingsTable( validation, problems, false, item => Expected( ( InspectionRow ) item, FindingsText.FindingStatusStale ) );
        Check( ReferenceEquals( problems.SelectedItem, selected ) && buffer.Draft == pending && Preserved( book, bytes ),
            "Marking the validation stale lost the selection or changed the draft or the book" );
        validation.CloseTestSession();

        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>ﬀ and ﬃ.</p></body></html>";
        var ( proofing, _, findings ) = OpenProofingIssues( source );
        CheckFindingsTable( proofing, findings, true, item => Proofed( item, ProofingText.RibbonUnresolved ) );
        findings.SelectedIndex = 0;
        Execute( proofing, "ignore-once" );
        CheckFindingsTable( proofing, findings, true, item => Proofed( item, findings.Items.IndexOf( item ) == 0 ? ProofingText.ProofingStatusIgnored : ProofingText.RibbonUnresolved ) );
        Check( proofing.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && !proofing.Session.HasDrafts, "Listing the proofing table changed the book" );
        proofing.CloseTestSession();
        return;
        string[] Expected( InspectionRow row, string status ) => [ FindingsTable.Caption( row.Level ), FindingCaptions.Caption( row.Family ), status ];
        string[] Proofed( object item, string status ) => [ FindingsText.SuggestionLabel, ProofingResultsDialog.KindCaption( ( ( ViewChoice<ProofingFindingRow> ) item ).Value.Finding ), status ];
    }

    /// <summary>
    /// Checks that <paramref name="list"/> sits under the findings table header and that every realized row shows the
    /// severity, category and status that <paramref name="expected"/> gives its item: in columns aligned with the header,
    /// or, when <paramref name="compact"/> says the dock is too narrow for them, without the header on one line of its own.
    /// </summary>
    private static void CheckFindingsTable( StudioWindow studio, ListBox list, bool compact, Func<object, string[]> expected )
    {
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var header = list.GetVisualParent()!.GetVisualChildren().OfType<FindingsColumns>().Single( line => line.Classes.Contains( "studio-findings-header" ) );
        string[] columns = [ FindingsText.FindingsColumnSeverity, FindingsText.FindingsColumnCategory, FindingsText.FindingsColumnStatus ];
        Check( header.Cells.OfType<TextBlock>().Select( cell => cell.Text ).SequenceEqual( columns ) && header.IsCompact == compact
            && header.Cells.All( cell => cell.IsVisible != compact ) && ( !compact || header.Bounds.Height == 0 ),
            compact ? "The header of a narrow findings table is still shown" : "The findings table header does not name its columns" );
        var rows = list.GetVisualDescendants().OfType<FindingsColumns>().Where( line => line.Classes.Contains( "studio-findings-columns" ) ).ToArray();
        Check( rows.Length > 0 && rows.Length == list.GetRealizedContainers().Count(), "Not every realized finding is a row of the findings table" );
        foreach ( var row in rows )
        {
            var item = row.FindAncestorOfType<ListBoxItem>()!.DataContext!;
            string?[] cells = [ row.Cells[ 0 ].GetVisualDescendants().OfType<TextBlock>().Single().Text,
                ( ( TextBlock ) row.Cells[ 1 ] ).Text,
                ( ( TextBlock ) row.Cells[ 2 ] ).Text ];
            var summary = string.Join( " · ", cells );
            var name = AutomationProperties.GetName( row.GetVisualParent()! ) ?? "";
            Check( cells.SequenceEqual( expected( item ) ) && name.StartsWith( summary + " · ", StringComparison.Ordinal ),
                "A findings row does not name its severity, category and status first: " + summary + " / " + name );
            if ( compact )
            {
                // The three values stand on one line of their own, which the row holds whole.
                var compactLine = row.Compact ?? throw new CheckFailedException( "A findings row has no compact line" );
                var line = compactLine.GetVisualDescendants().OfType<TextBlock>().Single();
                Check( row.IsCompact && compactLine.IsVisible && row.Cells.All( cell => !cell.IsVisible ) && line.Text == summary
                    && line.TextLayout.TextLines.Count == 1 && compactLine.Bounds.Right <= row.Bounds.Width + ColumnAlignmentTolerance,
                    "A narrow findings row does not show its severity, category and status on one line: " + line.Text );
                continue;
            }

            // Each cell starts where its header column starts, is as wide and does not reach past the row.
            Check( !row.IsCompact && !row.Compact!.IsVisible, "A wide findings row shows its compact line" );
            for ( var column = 0; column < columns.Length; column ++ )
            {
                var cell = row.Cells[ column ];
                var start = cell.TranslatePoint( default, header )!.Value.X;
                var right = cell.TranslatePoint( new( cell.Bounds.Width, 0 ), row )!.Value.X;
                Check( Math.Abs( start - header.Cells[ column ].Bounds.X ) < ColumnAlignmentTolerance
                    && Math.Abs( cell.Bounds.Width - header.Cells[ column ].Bounds.Width ) < ColumnAlignmentTolerance && right <= row.Bounds.Width + ColumnAlignmentTolerance,
                    $"Column {column} of a findings row is not aligned with the header or is cut off" );
            }
        }
    }

    /// <summary>How far, in device-independent pixels, a findings cell may stand from its header column.</summary>
    private const double ColumnAlignmentTolerance = 1;

    // Issue #464 (real screenshots of the findings table and selected correction): the panel with ignored findings and a
    // selected misspelling whose suggestions are listed, so a person can review the status, basis and suggestion layout.
    private void CaptureProofingFindings() => Test( "The proofing findings panel with statuses and suggestion choices renders in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Proofing panel captures need a capture report." );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proof</title></head><body><p>ﬀ opens it, and teh closes it.</p></body></html>";
        WithInstalledDictionary( source,
            [ "the", "ten", "tea", "opens", "it", "and", "closes", "a", "small", "editorial", "test" ],
            ( studio, _ ) =>
        {
            var findings = ReadProofingCandidates( studio );
            // The ligature is a typography finding and, as an unknown word, a spelling finding; both are ignored.
            Check( findings.Length == 3, "The capture's findings were not the ligature twice and the misspelling: " + string.Join( "; ", findings.Select( finding => finding.Evidence ) ) );
            Execute( studio, "panel-issues", "proof-issue-next", "ignore-once", "proof-issue-next", "ignore-once", "proof-issue-next" );
            Check( Find<ListBox>( studio, "StudioProofingSuggestions" ).ItemCount == 3, "The selected misspelling did not list its suggestions" );
            foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
            {
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                report.Add( studio, "proofing-findings-" + theme, "panel", theme );
            }
        } );
    } );
}
