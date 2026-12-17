using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.Automation.Localization;


using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The Transform rules Text tab (#454): the native rule editor over the shared Core engine, opened from the Preparation
// ribbon, with its dry run, its changes accepted one by one, the before/after compare and the explicit Apply.
internal sealed partial class GuiSuite
{
    private const string FirstRuleChapter = "<p id='a'>Његош -- песник „Горски вијенац“ (1847) -- крај.</p><p>Djordje -- Đorđe</p>";
    private const string SecondRuleChapter = "<p>Drugo poglavlje -- kraj</p>";

    private void TransformRuleEditorChecks()
    {
        // Issue #585, owner decision of 2026-12-10 (rule sets persist in the user data settings): rules kept in the editor are written
        // to the person's rules library as well as the project, and a project without rules of its own starts from them in the editor;
        // the project's own rules still win.
        Test( "Rules kept in the text rule editor are stored in the user data settings and start the editor of a project without rules",
            () =>
        {
            var ( studio, dialog, command ) = PreviewDashRule();
            InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
            var kept = studio.State.TextTransformRules;
            Check( kept is not null && studio.TransformRules.Rules.Select( rule => rule.Name ).SequenceEqual( [ "Crtice" ] ), "The editor did not keep the rule with the project" );

            studio.State.TextTransformRules = null;
            Check( studio.TransformRules.Rules.Select( rule => rule.Name ).SequenceEqual( [ "Crtice" ] ), "A project without rules did not start from the person's rules" );
            var ( reopened, closing ) = OpenViewDialog<TransformRulesDialog>( studio, "print-text-rules" );
            Check( Find<ListBox>( reopened, "TransformRuleList" ).ItemCount == 1, "The editor of a project without rules did not list the person's rules" );
            reopened.Close();
            Pump( closing );

            studio.State.TextTransformRules = TransformRuleFile.Serialize( new( [ TextTransformRule.Create( "Projekat", TextMatchKind.Literal, "a", "b" ) ] ) );
            Check( studio.TransformRules.Rules.Select( rule => rule.Name ).SequenceEqual( [ "Projekat" ] ), "The person's rules replaced the project's own rules" );
            studio.CloseTestSession();
        } );

        // Issues #585 and #598 ("drops a file that is no longer readable rather than failing to open the project"): Core carries a
        // project's saved rules files as text since the rules left it (#649), so the application's project reader is where their
        // owner rereads them. A damaged file is dropped there and a readable one is kept, before any editor parses either.
        Test( "Reading a project drops a saved rules file that can no longer be read and keeps a readable one",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var kept = TransformRuleFile.Serialize( new( [ TextTransformRule.Create( "Projekat", TextMatchKind.Literal, "a", "b" ) ] ) );
            studio.State.TextTransformRules = kept;
            studio.State.CssTransformRules = "{";
            var path = Path.Combine( TempDirectory, "damaged-rules.bookproof" );
            Pump( studio.Session.Project.SaveAsync( path ) );

            var read = new WorkspaceFiles( new StudioOptions().Pdf ).ReadProjectAsync( path, CancellationToken.None );
            Pump( read );
            Check( read.Result.Project.Workspace is { CssTransformRules: null } workspace && workspace.TextTransformRules == kept,
                "A damaged rules file reached the workspace, or a readable one was dropped" );
            studio.CloseTestSession();
        } );

        // Issue #454 (ordered unlimited enable/reorder/add/remove rules, literal/regex matches, scope, validation; no implicit
        // canonical edit): the Preparation ribbon's Text rules and Add rule open the editor, which adds, edits, reorders,
        // switches off and removes rules and names a rule that cannot run, while CSS and HTML rules still wait (#455, #456);
        // Cancel keeps no rule and leaves both books, the drafts, the dirty state and the history as they were.
        Test( "The Preparation ribbon opens the text rule editor, which adds, edits, reorders, switches off and removes rules, and Cancel changes nothing",
            () =>
        {
            var studio = OpenTransformBooks();
            var baseline = TransformBaseline( studio );
            ShowPreparationRibbon( studio );
            var catalog = PrintRibbonCommands.Create().ToDictionary( entry => entry.Id );
            // Issue #455 (Transform rules CSS tab) and issue #456 (Transform rules HTML tab) supersede the wait #454 recorded
            // here for the CSS and HTML rules: both rule editors exist now, so no rule command waits for its kind of rule and
            // each is enabled for the open Revision like the text rules.
            foreach ( var id in new[] { "print-text-rules", "print-add-rule", "print-css-rules", "print-html-rules" } )
            {
                Check( studio.CommandUnavailable( id ) is null && catalog[ id ].Waiting is null && studio.Commands[ id ].All( control => control.IsEnabled ),
                    id + " is not enabled for the open Revision" );
            }

            var ( dialog, command ) = OpenViewDialog<TransformRulesDialog>( studio, "print-add-rule" );
            var rules = Find<ListBox>( dialog, "TransformRuleList" );
            var firstName = UiText.Format( AutomationText.TransformRuleDefaultName, 1 );
            Check( rules.ItemCount == 1 && RuleProblem( dialog ) == CoreErrorText.Format( PreparationText.TransformRuleNeedsPattern, firstName )
                && !Find<Button>( dialog, "TransformApply" ).IsEnabled && Find<TextBlock>( dialog, "TransformStatus" ).Text == AutomationText.TransformDryRunRequired,
                "Add rule did not open the editor with one new rule that says what it needs" );

            EnterTransformRule( dialog, "Crtice", "--", "—" );
            Check( RuleProblem( dialog ) == "", "A complete rule was named as one that cannot run: " + RuleProblem( dialog ) );
            AddTransformRule( dialog, "Navodnici", "„([^“]*)“", "«$1»", regex: true );
            AddTransformRule( dialog, "Đorđe", "Djordje", "Đorđe" );
            Find<CheckBox>( dialog, "TransformRuleMatchCase" ).IsChecked = true;
            ClickNamed( dialog, "TransformRuleMoveUp" );
            Check( RuleRows( dialog ).SequenceEqual( [ "1. Crtice", "2. Đorđe", "3. Navodnici" ] ), "Move up did not reorder the rules: " + string.Join( " | ", RuleRows( dialog ) ) );

            Find<CheckBox>( dialog, "TransformRuleEnabled" ).IsChecked = false;
            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "(Dj";
            Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = 1;
            Check( RuleRows( dialog )[ 1 ] == UiText.Format( AutomationText.TransformRuleRowOff, "2. Đorđe" )
                && RuleProblem( dialog ) == CoreErrorText.Format( PreparationText.TransformRuleInvalidRegex, "Đorđe", 3 ),
                "A rule switched off, or its invalid expression, is not shown" );

            Find<TextBox>( dialog, "TransformRuleName" ).Text = " ";
            Check( RuleProblem( dialog ) == CoreErrorText.Format( PreparationText.TransformRuleNameNotValid, TransformRuleSet.MaximumNameLength ) && RuleRows( dialog )[ 1 ].Contains( "Đorđe", StringComparison.Ordinal ),
                "A blank name was taken or not refused" );

            rules.SelectedIndex = 2;
            Check( Find<TextBox>( dialog, "TransformRulePattern" ).Text == "„([^“]*)“" && Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex == 1 && RuleProblem( dialog ) == "",
                "Selecting a rule did not load it into the editor" );
            Find<ComboBox>( dialog, "TransformRuleScope" ).SelectedIndex = 1;
            Check( RuleProblem( dialog ) == CoreErrorText.Format( PreparationText.TransformRuleListsNoResources, "Navodnici" ) && Find<ListBox>( dialog, "TransformRuleDocuments" ).IsVisible,
                "A scope that lists no document was not refused" );
            Find<ListBox>( dialog, "TransformRuleDocuments" ).SelectedItems!.Add( "second.xhtml" );
            Check( RuleProblem( dialog ) == "", "A listed document did not make the scope usable" );

            rules.SelectedIndex = 1;
            ClickNamed( dialog, "TransformRuleRemove" );
            Check( RuleRows( dialog ).SequenceEqual( [ "1. Crtice", "2. Navodnici" ] ) && rules.SelectedIndex == 1, "Remove did not take out the selected rule" );

            InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
            Check( ReviewLeftUnchanged( studio, baseline ) && studio.TransformRules.Rules.IsEmpty,
                "Cancel kept a rule or changed a book, a draft, the dirty state or the history" );
        } );

        // Issue #454 (preview exact match count and original/derived anchors, reject/accept individually, explicit
        // transaction/Undo, unchanged original, Unicode): a dry run over Serbian Cyrillic and Latin text lists every change with
        // its compare and changes nothing; changes are accepted and rejected one by one with the changes they read or that read
        // them; Apply writes exactly the accepted ones to the Revision as one Undo step and the Original keeps its bytes.
        Test( "A dry run lists each change with its compare, single changes are accepted and rejected, and Apply writes the accepted ones as one Undo step",
            () =>
        {
            var studio = OpenTransformBooks();
            var ( first, second ) = TransformChapters( studio );
            var baseline = TransformBaseline( studio );
            Execute( studio, "workspace-print" );
            var ( dialog, command ) = OpenViewDialog<TransformRulesDialog>( studio, "print-text-rules" );
            Check( Find<ListBox>( dialog, "TransformRuleList" ).ItemCount == 0 && RuleProblem( dialog ) == AutomationText.TransformRuleNone, "The editor did not start without rules" );
            AddTransformRule( dialog, "Crtice", "--", "—" );
            AddTransformRule( dialog, "Razmaci", @"\s—\s", "\u2009—\u2009", regex: true );
            AddTransformRule( dialog, "Đorđe", "Djordje", "Đorđe" );
            AddTransformRule( dialog, "Navodnici", "„([^“]*)“", "«$1»", regex: true );

            RunTransformDryRun( dialog );
            var changes = Find<ListBox>( dialog, "TransformChanges" );
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.TransformDryRunSummary, 10, 10, 2, 0 ) && changes.ItemCount == 10
                && AcceptedChanges( dialog ).Count == 10
                && RuleRows( dialog )[ 0 ] == UiText.Format( AutomationText.TransformRuleRowFound, "1. Crtice", 4, 4 ),
                "The dry run did not list the ten changes of four rules over two documents: " + Find<TextBlock>( dialog, "TransformStatus" ).Text );
            Check( PreviewLeftUnchanged( studio, baseline ), "The dry run changed the Revision, a draft or the history" );
            Check( ChangeRows( dialog )[ 9 ] == UiText.Format( AutomationText.TransformChangeAccepted, 10, "Navodnici", "book.xhtml", "„Горски вијенац“", "«Горски вијенац»" ),
                "A Cyrillic change was not listed with its text before and after" );

            // The first dash reads " -- " in the source and the accepted changes write it with thin spaces; the spacing change
            // reads only the dash an earlier change wrote, so it is shown where that dash lies and named with the change it reads.
            Check( Compares( dialog, " -- ", "\u2009—\u2009", UiText.Format( AutomationText.TransformCompareChange, 1, "Crtice", "book.xhtml", AutomationText.TransformChangeStateAccepted ) ),
                "The first change was not compared in its source" );
            changes.SelectedIndex = 4;
            Check( Find<TextBlock>( dialog, "TransformCompareNote" ).Text == UiText.Format( AutomationText.TransformCompareDerived, 5, "Razmaci", "book.xhtml", AutomationText.TransformChangeStateAccepted, "1" ),
                "A change that reads written text was not named with the change it reads" );

            changes.SelectedIndex = 0;
            ClickNamed( dialog, "TransformReject" );
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 2, 3, 4, 6, 7, 8, 9, 10 ] ) && Find<TextBlock>( dialog, "TransformAcceptedCount" ).Text == UiText.Format( AutomationText.TransformAcceptedCount, 8, 10 )
                && changes.SelectedIndex == 0 && CompareMarked( dialog, "TransformCompareAfter" ) == "--",
                "Rejecting a change did not reject the change that reads it, or still showed it written" );
            changes.SelectedIndex = 4;
            ClickNamed( dialog, "TransformAccept" );
            Check( AcceptedChanges( dialog ).Count == 10, "Accepting a change did not accept the change it reads" );
            ClickNamed( dialog, "TransformReject" );
            changes.SelectedIndex = 8;
            ClickNamed( dialog, "TransformReject" );
            changes.SelectedIndex = 0;
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 1, 2, 3, 4, 6, 7, 8, 10 ] ) && CompareMarked( dialog, "TransformCompareAfter" ) == "—",
                "Single changes were not rejected one by one" );

            CheckReviewApplied( studio, dialog, command, baseline, UiText.Format( AutomationText.TransformRulesApplied, 8, 2 ),
                [ ( "Његош -- песник „Горски вијенац“ (1847) -- крај.", "Његош — песник «Горски вијенац» (1847)\u2009—\u2009крај." ), ( "Djordje -- Đorđe", "Djordje\u2009—\u2009Đorđe" ) ],
                ( " -- ", "\u2009—\u2009" ) );
            Check( studio.Session.ChangeVersion > baseline.Version && studio.TransformRules.Rules.Length == 4, "Apply did not advance the change version or did not keep the rules" );
            CheckApplyUndoRedo( studio, first, second );
        } );

        // Issue #454 (validation and bounded execution, invalid regex, catastrophic patterns; preserve valid and invalid drafts):
        // the editor states each refusal as the engine gives it, an invalid expression, a pattern stopped by its timeout, a rule
        // with too many matches and an invalid draft, offers no Apply for it, and an edit after a dry run makes it stale; a dry
        // run reads a valid draft without changing it, and none of this changes the book, a draft or the history.
        Test( "The rule editor states an invalid expression, a timeout, too many matches and an invalid draft truthfully, and a stale dry run cannot be applied",
            () =>
        {
            var book = TransformRuleBook();
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( "<p>" + new string( 'a', 40 ) + "!</p>" ) ) );
            Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", TransformRuleSource( "<p>" + new string( 'x', TransformPipeline.MaximumMatchesPerRule + 1 ) + "</p>" ) ) );
            var studio = OpenRevision( book );
            var ( revision, history ) = ( Snapshot( studio.Session.Project.After! ), studio.Session.HistoryCount );
            var ( dialog, command ) = OpenViewDialog<TransformRulesDialog>( studio, "print-add-rule" );
            var status = Find<TextBlock>( dialog, "TransformStatus" );
            var apply = Find<Button>( dialog, "TransformApply" );

            EnterTransformRule( dialog, "Izraz", "(ab", "x", regex: true );
            Check( RuleProblem( dialog ) == CoreErrorText.Format( PreparationText.TransformRuleInvalidRegex, "Izraz", 3 ), "An invalid expression was not named" );
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( RuleProblem( dialog ) ) && !apply.IsEnabled && Find<ListBox>( dialog, "TransformChanges" ).ItemCount == 0,
                "A dry run of an invalid expression was not refused with its reason: " + status.Text );

            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "(a+)+\\1$";
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( CoreErrorText.Format( PreparationText.TransformRuleTimedOut, "Izraz", "book.xhtml" ) ) && !apply.IsEnabled,
                "A backtracking pattern was not stopped by its timeout: " + status.Text );

            Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = 0;
            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "x";
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( CoreErrorText.Format( PreparationText.TransformRuleTooManyMatches, "Izraz", TransformPipeline.MaximumMatchesPerRule ) ) && !apply.IsEnabled,
                "A rule with too many matches was not refused: " + status.Text );

            var ( buffer, draft ) = EditTransformDraft( studio, "!</p>", "!</p><p>Nacrt!</p>" );
            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "!";
            Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = "?";
            RunTransformDryRun( dialog );
            Check( status.Text == UiText.Format( AutomationText.TransformDryRunSummary, 2, 2, 1, 0 ) && apply.IsEnabled && buffer.Draft == draft && buffer.Modified,
                "A dry run did not read the valid draft, or changed it: " + status.Text );

            Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = "¿";
            Check( status.Text == AutomationText.TransformDryRunStale && !apply.IsEnabled && Find<ListBox>( dialog, "TransformChanges" ).ItemCount == 0,
                "An edited rule left the dry run's changes to apply" );
            Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = "?";
            Check( apply.IsEnabled && Find<ListBox>( dialog, "TransformChanges" ).ItemCount == 2, "Restoring the rule did not restore its dry run" );

            var broken = draft + "<broken>";
            studio.Session.UpdateDraft( buffer, broken );
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( CoreErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, "book.xhtml" ) ) && !apply.IsEnabled && buffer.Draft == broken && buffer.Error is not null,
                "An invalid draft did not refuse the dry run, or was changed: " + status.Text );

            InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
            Check( Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history && buffer.Draft == broken && studio.TransformRules.Rules.IsEmpty,
                "A refused dry run or Cancel changed the book, the draft or the history" );
            return;

            string Refused( string message ) => UiText.Format( AutomationText.TransformDryRunRefused, message );
        } );

        // Issue #454 (stale revision guard, no implicit canonical edit, unchanged original): a document edited while the editor is
        // open refuses Apply with nothing written, and without a Revision the editor does not open, so the Original is never a
        // target of the rules.
        Test( "Apply is refused unwritten when a document changed after the dry run, and the rule editor needs a Revision",
            () =>
        {
            var studio = OpenTransformBooks();
            var ( baseline, dialog, command ) = OpenReview<TransformRulesDialog>( studio, "print-add-rule" );
            EnterTransformRule( dialog, "Crtice", "--", "—" );
            RunTransformDryRun( dialog );
            CheckStaleApplyRefused( studio, dialog, command, ( "Djordje", "Djordje Petrović" ), baseline );
            Check( studio.TransformRules.Rules.Length == 1, "A refused Apply did not keep the rules" );
            studio.CloseTestSession();
            CheckReviewNeedsRevision( TransformRuleBook(), "print-text-rules", "print-add-rule" );
        } );
    }

    private StudioWindow OpenTransformBooks() => OpenBooks( TransformRuleBook(), TransformRuleBook() );

    /// <summary>
    /// The bytes of both books, the history count, the dirty state and the change version before a review opens, which every
    /// review leaves as they were until Apply.
    /// </summary>
    private sealed record ReviewBaseline( Dictionary<string, byte[]> Original, Dictionary<string, byte[]> Revision, int History, bool Dirty, long Version )
    {
        /// <summary>The books and the history alone, for checks that follow a change of the dirty state or the version.</summary>
        public void Deconstruct( out Dictionary<string, byte[]> original, out Dictionary<string, byte[]> revision, out int history ) =>
            ( original, revision, history ) = ( Original, Revision, History );
    }

    private static ReviewBaseline TransformBaseline( StudioWindow studio ) =>
        new( Snapshot( studio.Session.Project.Before! ),
            Snapshot( studio.Session.Project.After! ),
            studio.Session.HistoryCount,
            studio.Session.Dirty,
            studio.Session.ChangeVersion );

    /// <summary>Opens a review's dialog through its command, with the baseline the review must keep until Apply.</summary>
    private static ( ReviewBaseline Baseline, Window Dialog, Task Command ) OpenReview<TDialog>( StudioWindow studio, string command )
        where TDialog : DialogView
    {
        var baseline = TransformBaseline( studio );
        var ( dialog, operation ) = OpenViewDialog<TDialog>( studio, command );
        return ( baseline, dialog, operation );
    }

    /// <summary>The sources of the Revision's two chapters before a review writes anything.</summary>
    private static ( string First, string Second ) TransformChapters( StudioWindow studio ) =>
        ( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ), studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) );

    /// <summary>Whether both books, the drafts, the dirty state, the change version and the history are as they were before a review opened.</summary>
    private static bool ReviewLeftUnchanged( StudioWindow studio, ReviewBaseline baseline ) =>
        BooksAndHistoryKept( studio, baseline ) && studio.Session.Dirty == baseline.Dirty && studio.Session.ChangeVersion == baseline.Version;

    /// <summary>
    /// Whether both books, the drafts and the history are as they were before a review opened, as after a review that stores
    /// only project settings, which marks the project changed.
    /// </summary>
    private static bool BooksAndHistoryKept( StudioWindow studio, ReviewBaseline baseline ) =>
        Preserved( studio.Session.Project.Before!, baseline.Original ) && Preserved( studio.Session.Project.After!, baseline.Revision ) && !studio.Session.HasDrafts
        && studio.Session.HistoryCount == baseline.History;

    /// <summary>
    /// Applies a review's accepted changes and checks that it wrote exactly the given replacements into the two chapters as one
    /// history step that keeps the Original and states the given status.
    /// </summary>
    private static void CheckReviewApplied( StudioWindow studio, Window dialog, Task command, ReviewBaseline baseline, string status, ( string Before, string After )[] inFirst,
        params ( string Before, string After )[] inSecond )
    {
        var ( first, second ) = TransformChapters( studio );
        InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
        var written = studio.Session.Project.After!;
        Check( written.GetDocumentSource( "book.xhtml" ) == Replaced( first, inFirst ) && written.GetDocumentSource( "second.xhtml" ) == Replaced( second, inSecond ),
            "Apply did not write exactly the accepted changes: " + written.GetDocumentSource( "book.xhtml" ) );
        Check( studio.Session.HistoryCount == baseline.History + 1 && studio.Session.Dirty && Preserved( studio.Session.Project.Before!, baseline.Original ) && studio.GlobalStatus.Text == status,
            "Apply was not one step or changed the Original: " + studio.GlobalStatus.Text );
    }

    /// <summary>
    /// Applies a review whose changes write inline styles under a validation profile that forbids them and checks that Apply was
    /// refused whole, with <paramref name="kept"/> still holding and a status other than <paramref name="appliedStatus"/>; then
    /// permits inline styles in the profile explicitly, as the refusal asks.
    /// </summary>
    private static void CheckInlineStylesRefusedThenPermitted( StudioWindow studio, Window dialog, Task command, string appliedStatus, Func<bool> kept, string what )
    {
        InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
        Check( kept() && !studio.Session.Project.Profile.AllowInlineStyles && studio.GlobalStatus.Text != appliedStatus && studio.GlobalStatus.Text!.Length > 0,
            $"A profile that forbids inline styles did not refuse the apply whole and keep {what}: " + studio.GlobalStatus.Text );
        studio.Session.ChangeValidationProfile( studio.Session.Project.Profile with
        {
            AllowInlineStyles = true
        } );
    }

    /// <summary>The source with each stretch replaced in turn, as a review that writes those changes leaves it.</summary>
    private static string Replaced( string source, params ReadOnlySpan<( string Before, string After )> replacements )
    {
        foreach ( var ( before, after ) in replacements )
        {
            source = source.Replace( before, after, StringComparison.Ordinal );
        }

        return source;
    }

    /// <summary>Whether a preview left the Revision's bytes, the drafts, the change version and the history as they were.</summary>
    private static bool PreviewLeftUnchanged( StudioWindow studio, ReviewBaseline baseline ) => Preserved( studio.Session.Project.After!, baseline.Revision )
        && !studio.Session.HasDrafts && studio.Session.HistoryCount == baseline.History && studio.Session.ChangeVersion == baseline.Version;

    /// <summary>Whether the review states that its preview was refused with the given reason and offers no Apply.</summary>
    private static bool PreviewRefusedWith( Window dialog, string reason ) =>
        Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.TransformDryRunRefused, reason ) && !Find<Button>( dialog, "TransformApply" ).IsEnabled;

    /// <summary>
    /// Checks that the last preview was refused with <paramref name="reason"/>, then corrects one field and checks that the
    /// corrected options preview the given number of changes.
    /// </summary>
    private static void CheckRefusalCorrected( Window dialog, string reason, TextBox field, string corrected, int changes )
    {
        Check( PreviewRefusedWith( dialog, reason ), "Options that cannot run did not refuse the preview: " + Find<TextBlock>( dialog, "TransformStatus" ).Text );
        field.Text = corrected;
        RunTransformDryRun( dialog );
        Check( Find<Button>( dialog, "TransformApply" ).IsEnabled && ChangeRows( dialog ).Length == changes, "The corrected options did not preview: " + string.Join( " | ", ChangeRows( dialog ) ) );
    }

    /// <summary>Whether a preparation review marks its kept preview stale after an option changed and offers neither its changes nor Apply.</summary>
    private static bool PreparationPreviewStale( Window dialog ) => Find<TextBlock>( dialog, "TransformStatus" ).Text == AutomationText.PreparationPreviewStale
        && !Find<Button>( dialog, "TransformApply" ).IsEnabled && ChangeRows( dialog ).Length == 0;

    /// <summary>Cancels a review and checks that both books, the drafts, the dirty state and the history are as they were before it opened.</summary>
    private static void CheckReviewCanceled( StudioWindow studio, Window dialog, Task command, ReviewBaseline baseline )
    {
        InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
        Check( ReviewLeftUnchanged( studio, baseline ), "Cancel changed a book, a draft, the dirty state or the history" );
    }

    /// <summary>Makes a chapter's draft invalid, previews, and checks that the preview is refused with the draft's reason and the draft kept as written.</summary>
    private static SourceBuffer CheckInvalidDraftRefusesPreview( StudioWindow studio, Window dialog, string path )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        var broken = buffer.Draft + "<broken>";
        studio.Session.UpdateDraft( buffer, broken );
        RunTransformDryRun( dialog );
        Check( PreviewRefusedWith( dialog, CoreErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, path ) ) && buffer.Draft == broken && buffer.Error is not null,
            "An invalid draft did not refuse the preview, or was changed: " + Find<TextBlock>( dialog, "TransformStatus" ).Text );
        return buffer;
    }

    /// <summary>Checks that one Undo restores both chapters as they were before an Apply and that Redo writes the changes again.</summary>
    /// <param name="studio">The workspace where the edits were applied.</param>
    /// <param name="first">The first chapter's source before Apply.</param>
    /// <param name="second">The second chapter's source before Apply.</param>
    /// <param name="changed">The chapter the applied changes rewrote, which Redo must write again.</param>
    private static void CheckApplyUndoRedo( StudioWindow studio, string first, string second, string changed = "second.xhtml" )
    {
        Execute( studio, "undo" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == first && studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) == second,
            "One Undo did not restore both chapters" );
        Execute( studio, "redo" );
        Check( studio.Session.Project.After!.GetDocumentSource( changed ) != ( changed == "book.xhtml" ? first : second ), "Redo did not write the changes again" );
    }

    /// <summary>Edits the first chapter after a preview and checks that Apply is then refused with nothing written and the draft kept.</summary>
    private static void CheckStaleApplyRefused( StudioWindow studio, Window dialog, Task command, ( string Before, string After ) edit, ReviewBaseline baseline )
    {
        var ( buffer, draft ) = EditTransformDraft( studio, edit.Before, edit.After );
        InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
        Check( studio.GlobalStatus.Text == ProjectsErrors.SourceTransformationChanged && studio.Session.HistoryCount == baseline.History && buffer.Draft == draft
            && Preserved( studio.Session.Project.After!, baseline.Revision ) && Preserved( studio.Session.Project.Before!, baseline.Original ),
            "Apply over a document changed since the preview was not refused unwritten: " + studio.GlobalStatus.Text );
    }

    /// <summary>Opens the text rule editor over the transform books in the Print workspace with one dash rule, dry run.</summary>
    private ( StudioWindow Studio, Window Dialog, Task Command ) PreviewDashRule()
    {
        var studio = OpenTransformBooks();
        Execute( studio, "workspace-print" );
        var ( dialog, command ) = OpenViewDialog<TransformRulesDialog>( studio, "print-text-rules" );
        AddTransformRule( dialog, "Crtice", "--", "—" );
        RunTransformDryRun( dialog );
        return ( studio, dialog, command );
    }

    /// <summary>Checks that a review command does not open without a Revision, so the read-only Original is never its target.</summary>
    /// <param name="original">The book opened as the Original, with no Revision beside it.</param>
    /// <param name="command">The review command that is executed.</param>
    /// <param name="unavailable">A command of the same review whose unavailability is checked, which may differ from the one executed.</param>
    private void CheckReviewNeedsRevision( Book original, string command, string unavailable )
    {
        var originalOnly = OpenStudio( "edit" );
        Pump( originalOnly.LoadBookAsync( BookSide.Original, original ) );
        var kept = Snapshot( originalOnly.Session.Project.Before! );
        Execute( originalOnly, command );
        Check( originalOnly.CommandUnavailable( unavailable ) == ControlsText.OpenARevisionEPUBFirst && originalOnly.GlobalStatus.Text == ControlsText.OpenARevisionEPUBFirst
            && !originalOnly.OwnedWindows.Any() && Preserved( originalOnly.Session.Project.Before!, kept ),
            command + " opened without a Revision, or changed the Original" );
        originalOnly.CloseTestSession();
    }

    private static ( SourceBuffer Buffer, string Draft ) EditTransformDraft( StudioWindow studio, string before, string after )
    {
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft.Replace( before, after, StringComparison.Ordinal );
        studio.Session.UpdateDraft( buffer, draft );
        return ( buffer, draft );
    }

    private static void AddTransformRule( Window dialog, string name, string pattern, string replacement, bool regex = false )
    {
        ClickNamed( dialog, "TransformRuleAdd" );
        EnterTransformRule( dialog, name, pattern, replacement, regex );
    }

    /// <summary>The navigation book whose two chapters hold Serbian Cyrillic and Latin text with double hyphens and low quotes.</summary>
    private Book TransformRuleBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( FirstRuleChapter ) ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", TransformRuleSource( SecondRuleChapter ) ) );
        return book;
    }

    private static string TransformRuleSource( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Pravila</title></head><body>" + body + "</body></html>";

    /// <summary>Types a rule into the editor's fields for the selected rule, as a person would.</summary>
    private static void EnterTransformRule( Window dialog, string name, string pattern, string replacement, bool regex = false )
    {
        Find<TextBox>( dialog, "TransformRuleName" ).Text = name;
        Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = regex ? 1 : 0;
        Find<TextBox>( dialog, "TransformRulePattern" ).Text = pattern;
        Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = replacement;
    }

    private static void RunTransformDryRun( Window dialog )
    {
        ClickNamed( dialog, "TransformDryRun" );
        Pump( () => ReviewOf( dialog ).PreviewTask );
    }

    /// <summary>The review a dialog window shows, whatever its dry run selects (#649: the review is a view of Automation).</summary>
    private static ITransformReview ReviewOf( Window dialog ) => ( ITransformReview ) dialog.Content!;

    /// <summary>Shows the Preparation ribbon of the Print workspace, where the rule commands are.</summary>
    private static void ShowPreparationRibbon( StudioWindow studio )
    {
        Execute( studio, "workspace-print" );
        SelectRibbonPage( studio, StudioRibbonTab.Preparation );
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Whether the compare marks the given stretch on each side and states the given note.</summary>
    private static bool Compares( Window dialog, string before, string after, string note ) => CompareMarked( dialog, "TransformCompareBefore" ) == before
        && CompareMarked( dialog, "TransformCompareAfter" ) == after && Find<TextBlock>( dialog, "TransformCompareNote" ).Text == note;

    /// <summary>Opens the dialog of a Preparation command, such as a rule editor or a review, from the ribbon, where the command is enabled for the open Revision.</summary>
    private static ( Window Dialog, Task Command ) OpenFromPreparationRibbon<TDialog>( StudioWindow studio, string command )
        where TDialog : DialogView
    {
        ShowPreparationRibbon( studio );
        Check( studio.CommandUnavailable( command ) is null && studio.Commands[ command ].All( control => control.IsEnabled ), command + " is not enabled for the open Revision" );
        return OpenViewDialog<TDialog>( studio, command );
    }

    /// <summary>
    /// Checks that an element rule editor opened with one new rule that says it needs a selector, and that it names a
    /// malformed selector once the rule has the given name.
    /// </summary>
    private static void CheckNewElementRule( Window dialog, string name, string selectorField )
    {
        var unnamed = UiText.Format( AutomationText.TransformRuleDefaultName, 1 );
        Check( RuleRows( dialog ).Length == 1 && RuleProblem( dialog ) == CoreErrorText.Format( PreparationText.CssRuleNeedsSelector, unnamed ) && !Find<Button>( dialog, "TransformApply" ).IsEnabled,
            "The editor did not open with one new rule that says what it needs" );
        Find<TextBox>( dialog, "TransformRuleName" ).Text = name;
        Find<TextBox>( dialog, selectorField ).Text = "p[";
        Check( RuleProblem( dialog ).StartsWith( CoreErrorText.Format( PreparationText.CssRuleSelectorNotValid, name, "" ), StringComparison.Ordinal ), "A malformed selector was not named: " + RuleProblem( dialog ) );
    }

    /// <summary>Writes a field of the selected rule and checks what the editor then says the rule needs; an empty problem means it can run.</summary>
    private static void EnterRuleField( Window dialog, string field, string text, string problem, string fault )
    {
        Find<TextBox>( dialog, field ).Text = text;
        Check( RuleProblem( dialog ) == problem, fault + ": " + RuleProblem( dialog ) );
    }

    /// <summary>Whether a dry run listed the given number of changes under the given summary.</summary>
    private static bool DryRunLists( Window dialog, int changes, string summary ) => ChangeRows( dialog ).Length == changes && Find<TextBlock>( dialog, "TransformStatus" ).Text == summary;

    /// <summary>
    /// Rejects the second change of a dry run and checks that the count and the compared tag follow, and that neither the
    /// dry run nor the decision changed the Revision or the history.
    /// </summary>
    private static void RejectSecondChange( StudioWindow studio, Window dialog, int accepted, int total, string tagAfter, Dictionary<string, byte[]> revision, int history )
    {
        Find<ListBox>( dialog, "TransformChanges" ).SelectedIndex = 1;
        ClickNamed( dialog, "TransformReject" );
        Check( Find<TextBlock>( dialog, "TransformAcceptedCount" ).Text == UiText.Format( AutomationText.TransformAcceptedCount, accepted, total )
            && CompareMarked( dialog, "TransformCompareAfter" ) == tagAfter, "Rejecting one change did not leave it out of the tag" );
        Check( Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history, "A dry run or a decision changed the Revision" );
    }

    private static string RuleProblem( Window dialog ) => Find<TextBlock>( dialog, "TransformRuleProblem" ).Text ?? "";

    private static string[] RuleRows( Window dialog ) =>
        [ .. Find<ListBox>( dialog, "TransformRuleList" ).Items.OfType<ViewChoice<string>>().Select( row => row.Caption ) ];

    private static string[] ChangeRows( Window dialog ) =>
        [ .. Find<ListBox>( dialog, "TransformChanges" ).Items.OfType<ViewChoice<int>>().Select( row => row.Caption ) ];

    /// <summary>The numbers of the changes whose rows say they are accepted.</summary>
    private static List<int> AcceptedChanges( Window dialog ) =>
        [ .. Find<ListBox>( dialog, "TransformChanges" ).Items.OfType<ViewChoice<int>>()
            .Where( row => row.Caption.StartsWith( AutomationText.TransformChangeAccepted[ .. AutomationText.TransformChangeAccepted.IndexOf( '{' ) ], StringComparison.Ordinal ) )
            .Select( row => row.Value ) ];

    /// <summary>The marked stretch of one side of the compare.</summary>
    private static string CompareMarked( Window dialog, string side ) =>
        Find<SelectableTextBlock>( dialog, side ).Inlines!.OfType<Run>().Single( run => run.Classes.Count > 0 ).Text ?? "";
}
