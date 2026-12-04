using Vipl.BookProof.App.Shell.Ribbon;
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
        // Issue #454 (ordered unlimited enable/reorder/add/remove rules, literal/regex matches, scope, validation; no implicit
        // canonical edit): the Preparation ribbon's Text rules and Add rule open the editor, which adds, edits, reorders,
        // switches off and removes rules and names a rule that cannot run, while CSS and HTML rules still wait (#455, #456);
        // Cancel keeps no rule and leaves both books, the drafts, the dirty state and the history as they were.
        Test( "The Preparation ribbon opens the text rule editor, which adds, edits, reorders, switches off and removes rules, and Cancel changes nothing",
            () =>
        {
            var studio = OpenBooks( TransformRuleBook(), TransformRuleBook() );
            var ( original, revision, history ) = ( Snapshot( studio.Session.Project.Before! ), Snapshot( studio.Session.Project.After! ), studio.Session.HistoryCount );
            Execute( studio, "workspace-print" );
            SelectRibbonPage( studio, StudioRibbonTab.Preparation );
            Dispatcher.UIThread.RunJobs();
            var catalog = PrintRibbonCommands.Create().ToDictionary( command => command.Id );
            foreach ( var id in new[] { "print-text-rules", "print-add-rule" } )
            {
                Check( studio.CommandUnavailable( id ) is null && catalog[ id ].Waiting is null && studio.Commands[ id ].All( control => control.IsEnabled ),
                    id + " is not enabled for the open Revision" );
            }

            foreach ( var ( id, issue ) in new[] { ( "print-css-rules", 455 ), ( "print-html-rules", 456 ) } )
            {
                Check( studio.CommandUnavailable( id ) == UiText.Format( UiText.PrintCommandNeedsRuleEditor, catalog[ id ].Title, issue )
                    && studio.Commands[ id ].All( control => !control.IsEnabled ), id + " does not wait for its kind of rule with its reason" );
            }

            var ( dirty, version ) = ( studio.Session.Dirty, studio.Session.ChangeVersion );
            var ( dialog, command ) = OpenTextDialog<TransformRulesDialog>( studio, "print-add-rule" );
            var rules = Find<ListBox>( dialog, "TransformRuleList" );
            var firstName = UiText.Format( UiText.TransformRuleDefaultName, 1 );
            Check( rules.ItemCount == 1 && RuleProblem( dialog ) == CoreErrorText.Format( CoreErrorText.TransformRuleNeedsPattern, firstName )
                && !Find<Button>( dialog, "TransformApply" ).IsEnabled && Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.TransformDryRunRequired,
                "Add rule did not open the editor with one new rule that says what it needs" );

            EnterTransformRule( dialog, "Crtice", "--", "—" );
            Check( RuleProblem( dialog ) == "", "A complete rule was named as one that cannot run: " + RuleProblem( dialog ) );
            ClickDialog( dialog, "TransformRuleAdd" );
            EnterTransformRule( dialog, "Navodnici", "„([^“]*)“", "«$1»", regex: true );
            ClickDialog( dialog, "TransformRuleAdd" );
            EnterTransformRule( dialog, "Đorđe", "Djordje", "Đorđe" );
            Find<CheckBox>( dialog, "TransformRuleMatchCase" ).IsChecked = true;
            ClickDialog( dialog, "TransformRuleMoveUp" );
            Check( RuleRows( dialog ).SequenceEqual( [ "1. Crtice", "2. Đorđe", "3. Navodnici" ] ), "Move up did not reorder the rules: " + string.Join( " | ", RuleRows( dialog ) ) );

            Find<CheckBox>( dialog, "TransformRuleEnabled" ).IsChecked = false;
            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "(Dj";
            Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = 1;
            Check( RuleRows( dialog )[ 1 ] == UiText.Format( UiText.TransformRuleRowOff, "2. Đorđe" )
                && RuleProblem( dialog ) == CoreErrorText.Format( CoreErrorText.TransformRuleInvalidRegex, "Đorđe", 3 ),
                "A rule switched off, or its invalid expression, is not shown" );

            Find<TextBox>( dialog, "TransformRuleName" ).Text = " ";
            Check( RuleProblem( dialog ) == CoreErrorText.Format( CoreErrorText.TransformRuleNameNotValid, TransformRuleSet.MaximumNameLength ) && RuleRows( dialog )[ 1 ].Contains( "Đorđe", StringComparison.Ordinal ),
                "A blank name was taken or not refused" );

            rules.SelectedIndex = 2;
            Check( Find<TextBox>( dialog, "TransformRulePattern" ).Text == "„([^“]*)“" && Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex == 1 && RuleProblem( dialog ) == "",
                "Selecting a rule did not load it into the editor" );
            Find<ComboBox>( dialog, "TransformRuleScope" ).SelectedIndex = 1;
            Check( RuleProblem( dialog ) == CoreErrorText.Format( CoreErrorText.TransformRuleListsNoResources, "Navodnici" ) && Find<ListBox>( dialog, "TransformRuleDocuments" ).IsVisible,
                "A scope that lists no document was not refused" );
            Find<ListBox>( dialog, "TransformRuleDocuments" ).SelectedItems!.Add( "second.xhtml" );
            Check( RuleProblem( dialog ) == "", "A listed document did not make the scope usable" );

            rules.SelectedIndex = 1;
            ClickDialog( dialog, "TransformRuleRemove" );
            Check( RuleRows( dialog ).SequenceEqual( [ "1. Crtice", "2. Navodnici" ] ) && rules.SelectedIndex == 1, "Remove did not take out the selected rule" );

            InvokeTextDialogButton( dialog, UiText.Cancel, command );
            Check( Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts && studio.Session.Dirty == dirty
                && studio.Session.ChangeVersion == version && studio.Session.HistoryCount == history && studio.TransformRules.Rules.IsEmpty,
                "Cancel kept a rule or changed a book, a draft, the dirty state or the history" );
            studio.CloseTestSession();
        } );

        // Issue #454 (preview exact match count and original/derived anchors, reject/accept individually, explicit
        // transaction/Undo, unchanged original, Unicode): a dry run over Serbian Cyrillic and Latin text lists every change with
        // its compare and changes nothing; changes are accepted and rejected one by one with the changes they read or that read
        // them; Apply writes exactly the accepted ones to the Revision as one Undo step and the Original keeps its bytes.
        Test( "A dry run lists each change with its compare, single changes are accepted and rejected, and Apply writes the accepted ones as one Undo step",
            () =>
        {
            var studio = OpenBooks( TransformRuleBook(), TransformRuleBook() );
            var book = studio.Session.Project.After!;
            var ( first, second ) = ( book.GetDocumentSource( "book.xhtml" ), book.GetDocumentSource( "second.xhtml" ) );
            var ( original, revision, history ) = ( Snapshot( studio.Session.Project.Before! ), Snapshot( book ), studio.Session.HistoryCount );
            Execute( studio, "workspace-print" );
            var version = studio.Session.ChangeVersion;
            var ( dialog, command ) = OpenTextDialog<TransformRulesDialog>( studio, "print-text-rules" );
            Check( Find<ListBox>( dialog, "TransformRuleList" ).ItemCount == 0 && RuleProblem( dialog ) == UiText.TransformRuleNone, "The editor did not start without rules" );
            ClickDialog( dialog, "TransformRuleAdd" );
            EnterTransformRule( dialog, "Crtice", "--", "—" );
            ClickDialog( dialog, "TransformRuleAdd" );
            EnterTransformRule( dialog, "Razmaci", "\\s—\\s", "\u2009—\u2009", regex: true );
            ClickDialog( dialog, "TransformRuleAdd" );
            EnterTransformRule( dialog, "Đorđe", "Djordje", "Đorđe" );
            ClickDialog( dialog, "TransformRuleAdd" );
            EnterTransformRule( dialog, "Navodnici", "„([^“]*)“", "«$1»", regex: true );

            RunTransformDryRun( dialog );
            var changes = Find<ListBox>( dialog, "TransformChanges" );
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( UiText.TransformDryRunSummary, 10, 10, 2, 0 ) && changes.ItemCount == 10
                && AcceptedChanges( dialog ).Count == 10
                && RuleRows( dialog )[ 0 ] == UiText.Format( UiText.TransformRuleRowFound, "1. Crtice", 4, 4 ),
                "The dry run did not list the ten changes of four rules over two documents: " + Find<TextBlock>( dialog, "TransformStatus" ).Text );
            Check( book.GetDocumentSource( "book.xhtml" ) == first && Preserved( book, revision ) && !studio.Session.HasDrafts && studio.Session.HistoryCount == history
                && studio.Session.ChangeVersion == version, "The dry run changed the Revision, a draft or the history" );
            Check( ChangeRows( dialog )[ 9 ] == UiText.Format( UiText.TransformChangeAccepted, 10, "Navodnici", "book.xhtml", "„Горски вијенац“", "«Горски вијенац»" ),
                "A Cyrillic change was not listed with its text before and after" );

            // The first dash reads " -- " in the source and the accepted changes write it with thin spaces; the spacing change
            // reads only the dash an earlier change wrote, so it is shown where that dash lies and named with the change it reads.
            Check( CompareMarked( dialog, "TransformCompareBefore" ) == " -- " && CompareMarked( dialog, "TransformCompareAfter" ) == "\u2009—\u2009"
                && Find<TextBlock>( dialog, "TransformCompareNote" ).Text == UiText.Format( UiText.TransformCompareChange, 1, "Crtice", "book.xhtml", UiText.TransformChangeStateAccepted ),
                "The first change was not compared in its source" );
            changes.SelectedIndex = 4;
            Check( Find<TextBlock>( dialog, "TransformCompareNote" ).Text == UiText.Format( UiText.TransformCompareDerived, 5, "Razmaci", "book.xhtml", UiText.TransformChangeStateAccepted, "1" ),
                "A change that reads written text was not named with the change it reads" );

            changes.SelectedIndex = 0;
            ClickDialog( dialog, "TransformReject" );
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 2, 3, 4, 6, 7, 8, 9, 10 ] ) && Find<TextBlock>( dialog, "TransformAcceptedCount" ).Text == UiText.Format( UiText.TransformAcceptedCount, 8, 10 )
                && changes.SelectedIndex == 0 && CompareMarked( dialog, "TransformCompareAfter" ) == "--",
                "Rejecting a change did not reject the change that reads it, or still showed it written" );
            changes.SelectedIndex = 4;
            ClickDialog( dialog, "TransformAccept" );
            Check( AcceptedChanges( dialog ).Count == 10, "Accepting a change did not accept the change it reads" );
            ClickDialog( dialog, "TransformReject" );
            changes.SelectedIndex = 8;
            ClickDialog( dialog, "TransformReject" );
            changes.SelectedIndex = 0;
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 1, 2, 3, 4, 6, 7, 8, 10 ] ) && CompareMarked( dialog, "TransformCompareAfter" ) == "—",
                "Single changes were not rejected one by one" );

            InvokeTextDialogButton( dialog, UiText.TransformApply, command );
            var written = studio.Session.Project.After!;
            Check( written.GetDocumentSource( "book.xhtml" ) == first.Replace( "Његош -- песник „Горски вијенац“ (1847) -- крај.", "Његош — песник «Горски вијенац» (1847)\u2009—\u2009крај.", StringComparison.Ordinal )
                    .Replace( "Djordje -- Đorđe", "Djordje\u2009—\u2009Đorđe", StringComparison.Ordinal )
                && written.GetDocumentSource( "second.xhtml" ) == second.Replace( " -- ", "\u2009—\u2009", StringComparison.Ordinal ),
                "Apply did not write exactly the accepted changes: " + written.GetDocumentSource( "book.xhtml" ) );
            Check( studio.Session.HistoryCount == history + 1 && studio.Session.Dirty && studio.Session.ChangeVersion > version && Preserved( studio.Session.Project.Before!, original )
                && studio.GlobalStatus.Text == UiText.Format( UiText.TransformRulesApplied, 8, 2 ) && studio.TransformRules.Rules.Length == 4,
                "Apply was not one step, changed the Original or did not keep the rules: " + studio.GlobalStatus.Text );

            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == first && studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) == second,
                "One Undo did not restore both documents" );
            Execute( studio, "redo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) != second, "Redo did not write the changes again" );
            studio.CloseTestSession();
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
            var ( dialog, command ) = OpenTextDialog<TransformRulesDialog>( studio, "print-add-rule" );
            var status = Find<TextBlock>( dialog, "TransformStatus" );
            var apply = Find<Button>( dialog, "TransformApply" );
            string Refused( string message ) => UiText.Format( UiText.TransformDryRunRefused, message );

            EnterTransformRule( dialog, "Izraz", "(ab", "x", regex: true );
            Check( RuleProblem( dialog ) == CoreErrorText.Format( CoreErrorText.TransformRuleInvalidRegex, "Izraz", 3 ), "An invalid expression was not named" );
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( RuleProblem( dialog ) ) && !apply.IsEnabled && Find<ListBox>( dialog, "TransformChanges" ).ItemCount == 0,
                "A dry run of an invalid expression was not refused with its reason: " + status.Text );

            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "(a+)+\\1$";
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( CoreErrorText.Format( CoreErrorText.TransformRuleTimedOut, "Izraz", "book.xhtml" ) ) && !apply.IsEnabled,
                "A backtracking pattern was not stopped by its timeout: " + status.Text );

            Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = 0;
            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "x";
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( CoreErrorText.Format( CoreErrorText.TransformRuleTooManyMatches, "Izraz", TransformPipeline.MaximumMatchesPerRule ) ) && !apply.IsEnabled,
                "A rule with too many matches was not refused: " + status.Text );

            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft.Replace( "!</p>", "!</p><p>Nacrt!</p>", StringComparison.Ordinal );
            studio.Session.UpdateDraft( buffer, draft );
            Find<TextBox>( dialog, "TransformRulePattern" ).Text = "!";
            Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = "?";
            RunTransformDryRun( dialog );
            Check( status.Text == UiText.Format( UiText.TransformDryRunSummary, 2, 2, 1, 0 ) && apply.IsEnabled && buffer.Draft == draft && buffer.Modified,
                "A dry run did not read the valid draft, or changed it: " + status.Text );

            Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = "¿";
            Check( status.Text == UiText.TransformDryRunStale && !apply.IsEnabled && Find<ListBox>( dialog, "TransformChanges" ).ItemCount == 0,
                "An edited rule left the dry run's changes to apply" );
            Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = "?";
            Check( apply.IsEnabled && Find<ListBox>( dialog, "TransformChanges" ).ItemCount == 2, "Restoring the rule did not restore its dry run" );

            var broken = draft + "<broken>";
            studio.Session.UpdateDraft( buffer, broken );
            RunTransformDryRun( dialog );
            Check( status.Text == Refused( CoreErrorText.Format( CoreErrorText.FixOrDiscardTheInvalidDraftOf, "book.xhtml" ) ) && !apply.IsEnabled && buffer.Draft == broken && buffer.Error is not null,
                "An invalid draft did not refuse the dry run, or was changed: " + status.Text );

            InvokeTextDialogButton( dialog, UiText.Cancel, command );
            Check( Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history && buffer.Draft == broken && studio.TransformRules.Rules.IsEmpty,
                "A refused dry run or Cancel changed the book, the draft or the history" );
            studio.CloseTestSession();
        } );

        // Issue #454 (stale revision guard, no implicit canonical edit, unchanged original): a document edited while the editor is
        // open refuses Apply with nothing written, and without a Revision the editor does not open, so the Original is never a
        // target of the rules.
        Test( "Apply is refused unwritten when a document changed after the dry run, and the rule editor needs a Revision",
            () =>
        {
            var studio = OpenBooks( TransformRuleBook(), TransformRuleBook() );
            var ( original, revision, history ) = ( Snapshot( studio.Session.Project.Before! ), Snapshot( studio.Session.Project.After! ), studio.Session.HistoryCount );
            var ( dialog, command ) = OpenTextDialog<TransformRulesDialog>( studio, "print-add-rule" );
            EnterTransformRule( dialog, "Crtice", "--", "—" );
            RunTransformDryRun( dialog );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft.Replace( "Djordje", "Djordje Petrović", StringComparison.Ordinal );
            studio.Session.UpdateDraft( buffer, draft );
            InvokeTextDialogButton( dialog, UiText.TransformApply, command );
            Check( studio.GlobalStatus.Text == CoreErrorText.SourceTransformationChanged && studio.Session.HistoryCount == history && buffer.Draft == draft
                && Preserved( studio.Session.Project.After!, revision ) && Preserved( studio.Session.Project.Before!, original ) && studio.TransformRules.Rules.Length == 1,
                "Apply over a document changed since the dry run was not refused unwritten: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();

            var originalOnly = OpenStudio( "edit" );
            Pump( originalOnly.LoadBookAsync( BookSide.Original, TransformRuleBook() ) );
            var kept = Snapshot( originalOnly.Session.Project.Before! );
            Execute( originalOnly, "print-text-rules" );
            Check( originalOnly.CommandUnavailable( "print-add-rule" ) == UiText.OpenARevisionEPUBFirst && originalOnly.GlobalStatus.Text == UiText.OpenARevisionEPUBFirst
                && !originalOnly.OwnedWindows.Any() && Preserved( originalOnly.Session.Project.Before!, kept ),
                "The rule editor opened without a Revision, or changed the Original" );
            originalOnly.CloseTestSession();
        } );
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
    private static void EnterTransformRule( TransformRulesDialog dialog, string name, string pattern, string replacement, bool regex = false )
    {
        Find<TextBox>( dialog, "TransformRuleName" ).Text = name;
        Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = regex ? 1 : 0;
        Find<TextBox>( dialog, "TransformRulePattern" ).Text = pattern;
        Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = replacement;
    }

    private static void ClickDialog( Window dialog, string name ) => Find<Button>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

    private static void RunTransformDryRun( TransformRulesDialog dialog )
    {
        ClickDialog( dialog, "TransformDryRun" );
        Pump( () => dialog.PreviewTask );
    }

    private static string RuleProblem( TransformRulesDialog dialog ) => Find<TextBlock>( dialog, "TransformRuleProblem" ).Text ?? "";

    private static string[] RuleRows( TransformRulesDialog dialog ) =>
        [ .. Find<ListBox>( dialog, "TransformRuleList" ).Items.OfType<ViewChoice<string>>().Select( row => row.Caption ) ];

    private static string[] ChangeRows( TransformRulesDialog dialog ) =>
        [ .. Find<ListBox>( dialog, "TransformChanges" ).Items.OfType<ViewChoice<int>>().Select( row => row.Caption ) ];

    /// <summary>The numbers of the changes whose rows say they are accepted.</summary>
    private static List<int> AcceptedChanges( TransformRulesDialog dialog ) =>
        [ .. Find<ListBox>( dialog, "TransformChanges" ).Items.OfType<ViewChoice<int>>()
            .Where( row => row.Caption.StartsWith( UiText.TransformChangeAccepted[ .. UiText.TransformChangeAccepted.IndexOf( '{' ) ], StringComparison.Ordinal ) )
            .Select( row => row.Value ) ];

    /// <summary>The marked stretch of one side of the compare.</summary>
    private static string CompareMarked( TransformRulesDialog dialog, string side ) =>
        Find<SelectableTextBlock>( dialog, side ).Inlines!.OfType<Run>().Single( run => run.Classes.Count > 0 ).Text ?? "";
}
