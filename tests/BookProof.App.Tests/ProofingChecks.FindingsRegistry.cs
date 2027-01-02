using Vipl.BookProof.Proofing.Localization;
using InputPointer = Avalonia.Input.Pointer;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    // #646, #470 and #602 (ad637116, 5dc6059b). Publication can precede repainting the table.
    // Even identical evidence from a later run cannot authorize navigation through earlier rows.
    [ AvaloniaFact( DisplayName = "Problem shortcuts refuse a replaced run until the displayed rows catch up" ) ]
    public void ProblemShortcutsRefuseReplacedRun()
    {
        var definitions = StudioCommandCatalog.Definitions;
        var previous = definitions.Single( command => command.Id == "problem-previous" );
        var next = definitions.Single( command => command.Id == "problem-next" );
        Assert.True( previous.Shortcut == new CommandShortcut( Key.F8, ShortcutKeys.Shift ) && next.Shortcut == new CommandShortcut( Key.F8 ) );
        Assert.True( previous.Title == FindingsText.PreviousValidationProblem && next.Title == FindingsText.NextValidationProblem );
        var ( studio, _ ) = ShowInspectingStudio();
        try
        {
            LoadSecondChapterProblems( studio, "<p id='repeat'>One</p><p id='repeat'>Two</p>" );
            Execute( studio, "workspace-structure", "validation" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            var current = CheckValidationConsumers( studio, list );
            Assert.True( studio.CommandUnavailable( next.Id ) is null );
            var run = studio.Findings.Begin( FindingSource.Validation, FindingsInput.Of( studio.Session ) );
            var rows = current.Findings.OfType<ValidationFinding>().Select( finding => finding.Row ).ToArray();
            ValidationCheck check = new( version: studio.Session.ChangeVersion, findings: rows );
            Assert.True( studio.Findings.Publish( FindingsSnapshot.ForValidation( run, check ) ) );
            var selection = list.SelectedIndex;
            var navigation = studio.ProblemNavigationTask;
            var stale = FindingsText.ValidationProblemIsStaleRunValidationAndSelectThe;
            Assert.True( studio.CommandUnavailable( next.Id ) == stale && studio.CommandUnavailable( previous.Id ) == stale,
                "A replacement run authorized navigation through the old list" );
            Execute( studio, next.Id );
            Assert.True( studio.GlobalStatus.Text == stale && list.SelectedIndex == selection && ReferenceEquals( navigation, studio.ProblemNavigationTask ) );
            Execute( studio, "validation" );
            Assert.True( studio.CommandUnavailable( next.Id ) is null );
        }
        finally
        {
            studio.CloseTestSession();
        }
    }

    // Issues #464 and #602 (native searchable findings table; same published identities): search composes with severity,
    // uses the labels and locations the table displays, and never leaves an invisible finding actionable.
    [ AvaloniaFact( DisplayName = "Problems search matches validation and audit details and clears a filtered-out selection" ) ]
    public void ProblemsSearchMatchesValidation()
    {
        var studio = OpenAccessibilityProblems();
        var list = Find<ListBox>( studio, "StudioProblems" );
        var search = Find<TextBox>( studio, "StudioProblemsSearch" );
        var open = Find<Button>( studio, "StudioProblemOpenSource" );
        var book = studio.Session.Project.After!;
        var bytes = Snapshot( book );
        var history = studio.Session.HistoryCount;
        var row = list.Items.OfType<InspectionRow>().Single();
        var audit = list.Items.OfType<AccessibilityAuditFinding>().Single();

        Filter( "  BOOK.XHTML  " );
        Assert.True( list.Items.Contains( row ) && list.Items.Contains( audit ), "Source-path search did not find both kinds of problem" );
        Filter( row.DisplayName );
        Assert.True( ReferenceEquals( list.Items.Single(), row ), "Rule search did not return the published validation row" );
        Filter( FindingsText.RibbonAccessibilityAudit );
        Assert.True( ReferenceEquals( list.Items.Single(), audit ) && studio.CommandUnavailable( "problem-next" ) == FindingsText.NoValidationProblemsListed,
            "Search did not scope the audit and validation navigation independently" );
        list.SelectedItem = audit;
        // Issue #464: editing search immediately removes a hidden row from navigation, before a deferred layout pass.
        search.Text = row.DisplayName;
        Assert.True( ReferenceEquals( list.Items.Single(), row ) && list.SelectedItem is null && !open.IsEnabled,
            "An audit row hidden by typing could still be opened before the UI refreshed" );
        Filter( FindingsText.RibbonAccessibilityAudit );
        list.SelectedItem = audit;
        Execute( studio, "problem-filter-suggestions" );
        Assert.True( list is { ItemCount: 0, SelectedItem: null } && !open.IsEnabled, "A filtered-out result stayed available to open" );
        Execute( studio, "problem-filter-all" );
        Filter( "" );
        // Issue #464: the shared table can list just the native accessibility results by category.
        list.SelectedItem = row;
        SelectAccessibilityProblemCategory( studio );
        Assert.True( ReferenceEquals( list.Items.Single(), audit ) && list.SelectedItem is null && !open.IsEnabled,
            "The accessibility category kept a validation row selected or failed to show the audited finding" );
        // Issues #470 and #464: Previous and Next follow the explicitly selected audit category and reveal its source range.
        Execute( studio, "problem-next" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( ReferenceEquals( list.SelectedItem, audit ) && code.SelectedText == "<img src='a.png'/>",
            "Next did not reveal the listed accessibility finding" );
        list.SelectedItem = null;
        code.Select( 0, 0 );
        Execute( studio, "problem-previous" );
        // Issue #470: navigation refreshes the source pane. Read the selection from its live editor.
        Assert.True( ReferenceEquals( list.SelectedItem, audit ) && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "<img src='a.png'/>",
            "Previous did not reveal the listed accessibility finding" );
        Execute( studio, "problem-filter-suggestions" );
        Assert.True( list.ItemCount == 0 && studio.CommandUnavailable( "problem-next" ) == FindingsText.NoAccessibilityProblemsListed );
        Execute( studio, "problem-filter-all" );
        Execute( studio, "problem-category-all" );
        Assert.True( list.ItemCount == 2 && Preserved( book, bytes ) && studio.Session.HistoryCount == history,
            "Clearing the filters did not restore both findings or filtering changed the project" );
        studio.CloseTestSession();
        return;

        void Filter( string text )
        {
            search.Text = text;
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Issue #602 (Review table, Validation ribbon, navigation/counters consume the same results; shared counts and
    // navigation; invalid draft): the Problems table lists exactly the registry's validation findings, its counts, the
    // ribbon's severity counter and its category counter all count that one result, and Next problem steps through it.
    // A new run replaces the result for every consumer at once, and an invalid draft stays as it was typed.
    [ AvaloniaFact( DisplayName = "Validation problems the Validation ribbon its counters and problem navigation read one registry result and keep an invalid draft" ) ]
    public void ProblemsAndRibbonReadOneResult()
    {
        var ( studio, _ ) = ShowInspectingStudio();
        var book = LoadSecondChapterProblems( studio, "<p id='shared'>One</p><p id='shared' class='a'>Two</p>" );
        var bytes = Snapshot( book );
        Execute( studio, "workspace-structure", "validation" );
        var list = Find<ListBox>( studio, "StudioProblems" );
        var first = CheckValidationConsumers( studio, list );

        // Issue #470: changing how differences are compared does not stale the committed Validation ranges.
        var comparison = studio.Session.Project.Options;
        studio.Session.ChangeComparisonOptions( comparison with
        {
            IgnoreWhitespace = !comparison.IgnoreWhitespace
        } );
        Assert.True( studio.CommandUnavailable( "problem-next" ) is null,
            "Changing comparison settings disabled a current Validation range" );
        Execute( studio, "problem-next" );
        var expected = first.Findings.OfType<ValidationFinding>().OrderBy( finding => finding.Severity ).First().Row;
        Assert.True( ReferenceEquals( list.SelectedItem, expected ), "Next problem did not step to the registry's first listed finding" );
        Assert.True( ReferenceEquals( studio.Findings.Current( studio.Session, FindingSource.Validation ), first ),
            "Opening a finding replaced its published Validation snapshot" );

        // Issue #470: changing the validation profile keeps the published rows visible but makes their ribbon ranges stale.
        var profile = studio.Session.Project.Profile;
        studio.Session.ChangeValidationProfile( profile with
        {
            AllowInlineStyles = !profile.AllowInlineStyles
        } );
        var stale = FindingsText.ValidationProblemIsStaleRunValidationAndSelectThe;
        Assert.True( list.Items.Contains( expected ) && studio.CommandUnavailable( "problem-previous" ) == stale &&
            studio.CommandUnavailable( "problem-next" ) == stale && studio.Commands[ "problem-next" ].All( control => !control.IsEnabled ),
            "The Validation ribbon could still step through the old profile's findings" );
        Execute( studio, "problem-next" );
        Assert.True( ReferenceEquals( list.SelectedItem, expected ) && studio.GlobalStatus.Text == stale,
            "Stepping through stale findings changed the selection or gave a different refusal" );

        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( buffer, "<html" );
        Execute( studio, "validation" );
        var second = CheckValidationConsumers( studio, list );
        Assert.True( second.Run.Number > first.Run.Number && second.Findings.All( finding => finding.Id.Run == second.Run.Number ),
            "A new validation run did not replace the registry result" );
        Assert.True( studio.CommandUnavailable( "problem-next" ) is null, "Current committed results were not available while an invalid draft was pending" );
        Assert.True( buffer is { Draft: "<html", Error: not null } && Preserved( book, bytes ), "Publishing validation findings changed the invalid draft or the book" );
    }

    // Issue #602 (stale and cancelled runs; no stale overwrite): a validation run cancelled from the ribbon is recorded as
    // cancelled, and the registry, the table and the counters keep the last completed result, even after the cancelled
    // run's worker finishes late.
    [ AvaloniaFact( DisplayName = "A cancelled validation run never replaces the registry result the Problems table and counters show" ) ]
    public void CancelledValidationNeverReplacesResult()
    {
        using var gate = new ValidationGate();
        var studio = ShowValidationStudio( gate.Analysis );
        var book = LoadSecondChapterProblems( studio, "<p id='late'>One</p><p id='late'>Two</p>" );
        Execute( studio, "validation" );
        var list = Find<ListBox>( studio, "StudioProblems" );
        var completed = CheckValidationConsumers( studio, list );
        var validation = gate.StartOutdatedValidation( studio );
        try
        {
            WaitForUi( () => gate.Entered.IsSet );
            Assert.Equal( FindingsRunState.Running, studio.Findings.RunState( studio.Session, FindingSource.Validation ) );
            // The running validation holds the command router, so Cancel is clicked as a person would.
            studio.Commands[ "validation-cancel" ].OfType<Button>().First().RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            var canceled = CanceledValidationStatus( book );
            WaitForUi( () => studio.GlobalStatus.Text == canceled );
        }
        finally
        {
            gate.Release.Set();
        }
        Pump( validation );
        Assert.True( studio.Findings.RunState( studio.Session, FindingSource.Validation ) == FindingsRunState.Cancelled
            && ReferenceEquals( studio.Findings.Current( studio.Session, FindingSource.Validation ), completed ),
            "The cancelled run replaced the registry result" );
        Assert.True( list.Items.OfType<InspectionRow>().All( row => completed.Findings.OfType<ValidationFinding>().Any( finding => ReferenceEquals( finding.Row, row ) ) ),
            "The Problems table lists findings of the cancelled run" );
        Assert.True( Find<TextBlock>( studio, "StudioValidationCounter" ).Text == FindingsText.ValidationStale, "The cancelled run was counted as current" );
        Assert.True( book.GetDocumentSource( "second.xhtml" ).Contains( "id='late'", StringComparison.Ordinal ) );
    }

    // Issue #602: when a newer proofing request supersedes a manual check, the old check must leave the last result
    // available without reopening it, and it must leave Ignore once decisions for that result intact.
    [ AvaloniaFact( DisplayName = "A superseded manual proofing check keeps the previous result and its ignored occurrences" ) ]
    public void SupersededManualProofingCheckKeepsPreviousResult()
    {
        var text = string.Concat( Enumerable.Repeat( "<p>The story continues in this chapter.</p>", 256 ) );
        var source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>ﬀ and ﬃ.</p>" + text + "</body></html>";
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        Assert.True( ReadProofingCandidates( studio, "proof-typography" ).Length == 2, "The initial check did not publish the two ligatures" );
        Execute( studio, "panel-issues" );
        var list = Find<ListBox>( studio, "StudioProofingIssues" );
        var session = studio.Session;
        SupersedeCheck();
        Assert.True( list.ItemCount == 2, "The superseded check replaced the listed findings" );

        Execute( studio, "proof-issue-next", "ignore-once" );
        Assert.True( ReadProofingCandidates( studio, "proof-typography" ).Length == 1, "Ignore once did not hide the selected occurrence" );
        editor.Text = source.Replace( "ﬀ and ﬃ", "ﬀ but ﬃ", StringComparison.Ordinal );
        SupersedeCheck();
        editor.Text = source;
        Assert.True( ReadProofingCandidates( studio, "proof-typography" ).Length == 1, "The discarded check expired an Ignore once decision" );
        studio.CloseTestSession();
        return;

        void SupersedeCheck()
        {
            var shown = studio.Findings.Current( session, FindingSource.Proofing );
            var scan = studio.ExecuteAsync( "proof-typography" );
            Assert.True( studio.Findings.RunState( session, FindingSource.Proofing ) == FindingsRunState.Running, "The manual proofing check did not start" );
            var newer = studio.Findings.Begin( FindingSource.Proofing, FindingsInput.Of( session ) );
            WaitForUi( () => scan.IsCompleted || ViewWindows<ProofingResultsDialog>( studio ).Any() );
            var unexpected = ViewWindows<ProofingResultsDialog>( studio ).SingleOrDefault();
            if ( unexpected is not null )
            {
                InvokeTextDialogButton( unexpected, ControlsText.Cancel, scan );
            }
            Pump( scan );
            Assert.True( unexpected is null && ReferenceEquals( studio.Findings.Current( session, FindingSource.Proofing ), shown ) &&
                   studio.Findings.RunState( session, FindingSource.Proofing ) == FindingsRunState.Running,
                "The superseded check presented the previous result or disturbed the newer check" );
            studio.Findings.Cancel( newer );
        }
    }

    // Issue #602 (correction commands and accessibility consume the same results; no-reference review): the proofing table
    // lists the registry's proofing result of the revision alone, an ignore records its resolution in that result, and the
    // accessibility audit offers exactly the findings it published, counted from there.
    [ AvaloniaFact( DisplayName = "Proofing corrections and the accessibility audit read and resolve the registry results of the revision alone" ) ]
    public void CorrectionsReadRevisionResultsOnly()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>ﬀ and ﬃ.</p></body></html>";
        var ( studio, _, findings ) = OpenProofingIssues( source );
        var proofing = studio.Findings.Current( studio.Session, FindingSource.Proofing );
        Assert.True( proofing is { Input.Revision: not null } && studio.Session.Project.Before is null && ProofingRows().SequenceEqual( proofing.Open.OfType<ProofingFinding>().Select( finding => finding.Diagnostic ) ),
            "The proofing table does not list the registry's result of the revision" );
        findings.SelectedIndex = 0;
        Execute( studio, "ignore-once" );
        var resolved = studio.Findings.Current( studio.Session, FindingSource.Proofing )!;
        Assert.True( resolved.Run == proofing.Run && !ReferenceEquals( resolved, proofing ) && resolved.Findings.Count( finding => finding.Resolution == FindingResolution.Ignored ) == 1
            && findings.ItemCount == 2 && studio.Findings.Counts( studio.Session, FindingSource.Proofing ).Suggestions == 1,
            "Ignoring a finding did not record its resolution in the registry result" );
        // Issue #602: the published proofing result and the shared registry report the same unresolved count.
        Assert.True( resolved.Counts == studio.Findings.Counts( studio.Session, FindingSource.Proofing ) );
        findings.SelectedIndex = 0;
        Assert.True( studio.CommandUnavailable( "replace-proof-issue" ) == ProofingText.ProofingFindingResolved, "The resolved registry finding was still offered for correction" );
        studio.CloseTestSession();

        var audit = OpenRevisionSource( AuditedSource );
        IReadOnlyList<AccessibilityAuditFinding>? offered = null;
        audit.DialogAnswers.AccessibilityFindings = listed =>
        {
            offered = listed;
            return Task.FromResult<AccessibilityAuditFinding?>( null );
        };
        Execute( audit, "accessibility-audit" );
        var published = audit.Findings.Current( audit.Session, FindingSource.Accessibility );
        Assert.True( published is not null && offered is not null && offered.SequenceEqual( published.Findings.OfType<AccessibilityAuditFinding>() )
            && audit.GlobalStatus.Text == UiText.Format( FindingsText.AccessibilityAuditSummary, published.Counts.Errors, published.Counts.Warnings ),
            "The audit did not offer and count the findings it published" );
        audit.CloseTestSession();
        return;

        IEnumerable<ProofingDiagnostic> ProofingRows() => findings.Items.OfType<ViewChoice<ProofingFindingRow>>().Select( row => row.Value.Finding );
    }

    // Issues #464 and #602: a proofing finding that becomes stale during navigation cannot restore its range or switch Design to Code.
    [ AvaloniaFact( DisplayName = "Revealing a proofing finding keeps Design when a draft changes during navigation" ) ]
    public void RevealingProofingFindingKeepsDesign()
    {
        using var gate = new ValidationGate();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>A ﬀ ligature.</p></body></html>";
        var studio = OpenFindingsNavigationStudio( gate.Analysis, source );
        Execute( studio, "mode-edit" );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        Assert.True( ReadProofingCandidates( studio, "proof-typography" ).Length == 1, "The typography check did not find the ligature" );
        Execute( studio, "panel-issues", "view-design" );
        Find<ListBox>( studio, "StudioProofingIssues" ).SelectedIndex = 0;
        Assert.True( studio.State.Editor == EditorView.Design && studio.CommandUnavailable( "proof-issue-reveal" ) is null,
            "The finding could not be revealed from Design" );

        // An original-only resource change makes validation wait without invalidating revision-only proofing.
        studio.Session.Project.Before!.Resources[ "navigation-refresh.txt" ] = [ ( byte ) 'a' ];
        gate.Blocked = true;
        var reveal = studio.ExecuteAsync( "proof-issue-reveal" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = source.Replace( "ﬀ", "ff", StringComparison.Ordinal );
        gate.WhilePaused( reveal, () => studio.Session.UpdateDraft( buffer, draft ) );
        Assert.True( studio.State.Editor == EditorView.Design && buffer.Draft == draft && buffer.Modified,
            "An outdated finding switched to Code or changed the newer draft" );
        var revealed = UiText.Format( DocumentSurfacesText.LocationSelected, BookSide.Revision, buffer.Path, "" );
        Assert.True( studio.GlobalStatus.Text != revealed && studio.GlobalStatus.Text != DocumentSurfacesText.ThisElementHasNoVisibleDesignBlockUseCode,
            "An outdated proofing location was revealed after the workspace refreshed" );
    }

    // Issue #464: a native audit range can finish opening after the reader has activated another source.
    [ AvaloniaFact( DisplayName = "Revealing an audit finding preserves the other source activated during navigation" ) ]
    public void RevealingAuditFindingKeepsSourceActivatedMeanwhile()
    {
        using var gate = new ValidationGate();
        var studio = OpenFindingsNavigationStudio( gate.Analysis, AuditedSource );
        var original = studio.Session.Project.Before!;
        studio.DialogAnswers.AccessibilityFindings = _ => Task.FromResult<AccessibilityAuditFinding?>( null );
        Execute( studio, "workspace-review", "validation", "accessibility-audit", "focus-validation" );
        SelectAccessibilityProblemCategory( studio );
        var list = Find<ListBox>( studio, "StudioProblems" );
        list.SelectedItem = list.Items.OfType<AccessibilityAuditFinding>().Single();
        var open = Find<Button>( studio, "StudioProblemOpenSource" );

        // Changing the original makes the refresh validate again, without invalidating the revision-only audit.
        original.Resources[ "navigation-refresh.txt" ] = [ .. "changed"u8 ];
        gate.Blocked = true;
        open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        var reveal = studio.ProblemNavigationTask;
        var originalPath = original.Documents[ 0 ].Path;
        gate.WhilePaused( reveal, () =>
        {
            studio.ActivateBookSource( BookSide.Original, originalPath );
            Assert.True( studio.State.Editor == EditorView.Design, "The original fixture did not start in Design" );
        } );

        Assert.True( studio.State.ActiveSide == BookSide.Original && studio.State.ActivePath == originalPath && studio.State.Editor == EditorView.Design,
            "The superseded audit range changed the original's focus or editor" );
    }

    // Issues #602, #464 and #470: the native Problems table must retain accessibility findings alongside validation,
    // open the exact range, and refuse the same row after the input changes without applying the invalid draft.
    [ AvaloniaFact( DisplayName = "Problems lists accessibility and validation together and refuses stale audit navigation" ) ]
    public void ProblemsListsAccessibilityAndValidationTogether()
    {
        var studio = OpenAccessibilityProblems();
        var list = Find<ListBox>( studio, "StudioProblems" );
        var result = studio.Findings.Current( studio.Session, FindingSource.Accessibility )!;
        var finding = result.Findings.OfType<AccessibilityAuditFinding>().Single();
        var listedAudit = list.Items.OfType<AccessibilityAuditFinding>().SingleOrDefault();
        Assert.True( ReferenceEquals( listedAudit, finding ), "Problems did not list the published audit finding" );
        Assert.True( list.Items.OfType<InspectionRow>().Any(), "Problems did not also list the duplicate ID from validation" );
        Execute( studio, "problem-filter-suggestions" );
        Assert.False( list.Items.OfType<AccessibilityAuditFinding>().Any(), "The severity filter did not hide the accessibility finding" );
        Execute( studio, "problem-filter-all" );

        list.SelectedItem = finding;
        // Issue #464: a double-tap on the table's empty area must not reveal a previously selected finding.
        studio.UpdateLayout();
        var navigation = studio.ProblemNavigationTask;
        Assert.True( !DoubleTapFinding( studio, list ) && ReferenceEquals( studio.ProblemNavigationTask, navigation ),
            "Double-tapping the empty table opened the selected finding" );
        // Issue #464: modified Enter belongs to the workspace shortcut, not the selected finding.
        SendKey( list, Key.Enter, CommandKeyModifiers );
        Assert.True( ReferenceEquals( studio.ProblemNavigationTask, navigation ), "Modified Enter opened the selected finding" );
        var row = list.ContainerFromIndex( list.SelectedIndex ) ?? throw new CheckFailedException( "The selected finding had no row" );
        DoubleTapFinding( studio, row );
        Pump( studio.WhenIdleAsync() );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( code.SelectedText == "<img src='a.png'/>", "Double-tapping the finding did not select the exact audited element" );

        // Issue #602 (independent source inputs): changing the validation profile must leave published audit ranges usable.
        var profile = studio.Session.Project.Profile;
        studio.Session.ChangeValidationProfile( profile with
        {
            AllowInlineStyles = !profile.AllowInlineStyles
        } );
        Execute( studio, "validation" );
        Assert.True( ReferenceEquals( studio.Findings.Current( studio.Session, FindingSource.Accessibility ), result ) );
        list.SelectedItem = finding;
        code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        code.Select( 0, 0 );
        var open = Find<Button>( studio, "StudioProblemOpenSource" );
        open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        // Issue #602: after validation and navigation, the active pane owns the exact-range selection.
        code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( code.SelectedText == "<img src='a.png'/>", "The shared table did not select the exact audited element" );

        var book = studio.Session.Project.After!;
        var bytes = Snapshot( book );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, "<html" );
        var caret = code.CaretOffset;
        list.SelectedItem = finding;
        open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.GlobalStatus.Text == FindingsText.AccessibilityFindingsStale && code.CaretOffset == caret,
            "The shared table navigated to a stale accessibility finding" );

        // Issue #470 (stale validation ribbon navigation): audit rows stay listed, but stepping cannot move through obsolete ranges.
        SelectAccessibilityProblemCategory( studio );
        Assert.True( ReferenceEquals( list.Items.Single(), finding ) && studio.CommandUnavailable( "problem-previous" ) == FindingsText.AccessibilityFindingsStale &&
            studio.CommandUnavailable( "problem-next" ) == FindingsText.AccessibilityFindingsStale && studio.Commands[ "problem-next" ].All( control => !control.IsEnabled ),
            "Ribbon navigation stayed available for the stale audit" );
        list.SelectedItem = null;
        Execute( studio, "problem-next" );
        Assert.True( list.SelectedItem is null && code.CaretOffset == caret && studio.GlobalStatus.Text == FindingsText.AccessibilityFindingsStale,
            "The refused ribbon command selected or navigated to a stale audit row" );
        Assert.True( buffer is { Draft: "<html", Error: not null } && Preserved( book, bytes ), "Audit navigation applied or lost the invalid draft" );
    }

    private static bool DoubleTapFinding( StudioWindow studio, Control target )
    {
        var pointer = new InputPointer( InputPointer.GetNextFreeId(), PointerType.Touch, true );
        var release = new PointerEventArgs( InputElement.PointerReleasedEvent, target, pointer, studio, default, 0,
            new( RawInputModifiers.None, PointerUpdateKind.Other ), KeyModifiers.None );
        TappedEventArgs tap = new( InputElement.DoubleTappedEvent, release );
        target.RaiseEvent( tap );
        return tap.Handled;
    }

    private StudioWindow OpenAccessibilityProblems()
    {
        var source = AuditedSource.Replace( "<h1>Title</h1><p>", "<h1 id='duplicate'>Title</h1><p id='duplicate'>", StringComparison.Ordinal );
        // The book holds the picture, so that the duplicate identifier stays its only validation problem: a reference to a file that is not in
        // the book is one too (stabilization of December 2026, ValidationSuite).
        var book = Sample( "revision.epub" );
        book.Resources[ "a.png" ] = [ .. Convert.FromBase64String( GuiImagePng ) ];
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var studio = OpenRevision( book );
        studio.DialogAnswers.AccessibilityFindings = _ => Task.FromResult<AccessibilityAuditFinding?>( null );
        Execute( studio, "workspace-review", "validation", "accessibility-audit", "focus-validation" );
        return studio;
    }

    private static void SelectAccessibilityProblemCategory( StudioWindow studio )
    {
        var category = Find<ComboBox>( studio, "StudioProblemCategoryFilter" );
        category.SelectedItem = category.Items.Single( option => option?.ToString() == FindingsText.RibbonAccessibilityAudit );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Checks that the Problems table, its counts and the Validation ribbon's severity and category counters show the
    /// registry's current validation result of the session, and returns that result.
    /// </summary>
    private static FindingsSnapshot CheckValidationConsumers( StudioWindow studio, ListBox list )
    {
        var results = studio.Findings.Current( studio.Session, FindingSource.Validation ) ?? throw new CheckFailedException( "No validation result was published" );
        var rows = results.Findings.OfType<ValidationFinding>().Select( finding => finding.Row ).ToArray();
        var counts = results.Counts;
        var families = string.Join( " · ", RuleFamilyCount.For( rows.Select( row => row.Family ) ).Select( count => UiText.Format( UiText.ValidationFamilyCount, count.Family, count.Count ) ) );
        Assert.True( counts.Errors > 0 && list.ItemCount == rows.Length && list.Items.OfType<InspectionRow>().All( row => rows.Any( listed => ReferenceEquals( listed, row ) ) ),
            "The Problems table does not list the registry's validation findings" );
        Assert.True( Find<TextBlock>( studio, "StudioProblemCounts" ).Text == UiText.Format( FindingsText.ValidationProblemCounts, counts.Errors, counts.Warnings, counts.Suggestions ),
            "The Problems counts do not count the registry result" );
        Assert.True( Find<TextBlock>( studio, "StudioValidationCategoryCounter" ).Text == families, "The category counter does not count the registry result" );
        var counter = Find<TextBlock>( studio, "StudioValidationCounter" ).Text;
        Assert.True( counter == UiText.Format( FindingsText.ValidationCounts, counts.Errors, counts.Warnings ) || counter == FindingsText.ValidationDraftsUnvalidated,
            "The ribbon counter does not count the registry result: " + counter );
        return results;
    }
}
