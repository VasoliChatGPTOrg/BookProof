using Vipl.BookProof.Automation.Localization;
using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The OCR heuristics review (#452): the Preparation ribbon's Heuristic processing command over the Core heuristics, with each rule
// switched on and tuned on its own, every proposal previewed with its rule, confidence and evidence, and the explicit Apply.
internal sealed partial class GuiSuite
{
    private const string FirstHeuristicChapter = "<p>The night was dark and the road ran on toward the old</p>\n<p>village where nobody waited for him any more.</p>\n"
        + "<p>* * *</p>\n<p>Ноћ је била тамна, а пут је водио према старом</p>\n<p>селу у којем га нико више није чекао.</p>";
    private const string SecondHeuristicChapter = "<p>CHAPTER 3</p>\n<p>It was a cold morning when the story began.</p>\n<p></p>\n<p>The second paragraph of the morning.</p>";

    // A first chapter whose two paragraphs open with indents typed as non-breaking spaces (#690).
    private const string IndentedChapter = "<p>&#160;&#160;&#160;&#160;The night was dark.</p>\n<p>&#160;&#160;&#160;&#160;Ноћ је била тамна.</p>";

    private void OcrHeuristicReviewChecks()
    {
        // Issue #452 (independently toggle and tune; off by default; each rule reports locations/confidence and before/after, allow
        // acceptance/rejection; no hidden mutation): the Preparation ribbon opens the review with every rule off while the profile's
        // heuristic processing is off; the rules switched on preview each proposal with its rule, confidence and evidence and count
        // them per rule without a change; a rejected proposal stays as written, Apply writes the accepted ones as one Undo step and
        // the Original keeps its bytes.
        Test( "The Preparation ribbon opens the OCR heuristics review with every rule off, previews each proposal with its evidence and applies the accepted ones as one Undo step",
            () =>
        {
            var studio = OpenHeuristicBooks();
            var ( first, second ) = TransformChapters( studio );
            var baseline = TransformBaseline( studio );
            var ( dialog, command ) = OpenFromPreparationRibbon<OcrHeuristicsDialog>( studio, "print-heuristics" );
            Check( Enum.GetValues<HeuristicRule>().All( rule => Find<CheckBox>( dialog, "Heuristic" + rule ).IsChecked == false ) && !Find<NumericUpDown>( dialog, "HeuristicUnwrapFactor" ).IsEnabled
                && Find<TextBlock>( dialog, "TransformStatus" ).Text == AutomationText.PreparationPreviewRequired && !Find<Button>( dialog, "TransformApply" ).IsEnabled,
                "The review did not open with every rule off while heuristic processing is off" );

            PreviewFixtureHeuristics( dialog );
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.PreparationSummary, 5, 2, 0 ) && ChangeRows( dialog ).Length == 5
                && ChangeRows( dialog ).Take( 2 ).SequenceEqual( [ HeuristicRow( 1, HeuristicRule.Unwrap, "book.xhtml", "</p>" + AutomationText.TransformLineBreakMarker + "<p>", " " ),
                    HeuristicRow( 2, HeuristicRule.SceneBreaks, "book.xhtml", "<p>* * *</p>", "<p>⁂</p>" ) ] )
                && ChangeRows( dialog )[ 3 ] == HeuristicRow( 4, HeuristicRule.Headings, "second.xhtml", "<p>CHAPTER 3</p>", "<h1>CHAPTER 3</h1>" ),
                "The preview did not list each proposal with its rule and confidence: " + string.Join( " | ", ChangeRows( dialog ) ) );
            Check( Find<TextBlock>( dialog, "HeuristicFindings" ).Text == string.Join( AutomationText.HeuristicFindingSeparator,
                HeuristicFound( HeuristicRule.SceneBreaks, 1 ), HeuristicFound( HeuristicRule.BlankParagraphs, 1 ), HeuristicFound( HeuristicRule.Headings, 1 ),
                HeuristicFound( HeuristicRule.Unwrap, 2 ) ),
                "The findings per rule were not stated: " + Find<TextBlock>( dialog, "HeuristicFindings" ).Text );
            Check( PreviewLeftUnchanged( studio, baseline ), "The preview changed the Revision, a draft or the history" );

            var changes = Find<ListBox>( dialog, "TransformChanges" );
            changes.SelectedIndex = 3;
            var note = Find<TextBlock>( dialog, "TransformCompareNote" ).Text ?? "";
            Check( note.StartsWith( UiText.Format( AutomationText.PreparationCompareChange, 4, HeuristicKind( HeuristicRule.Headings ), "second.xhtml", AutomationText.TransformChangeStateAccepted, "" ), StringComparison.Ordinal )
                && note.Contains( UiText.Format( AutomationText.HeuristicEvidenceFor, PreparationText.HeuristicEvidenceCapitals ), StringComparison.Ordinal )
                && CompareMarked( dialog, "TransformCompareBefore" ) == "<p>CHAPTER 3</p>" && CompareMarked( dialog, "TransformCompareAfter" ) == "<h1>CHAPTER 3</h1>",
                "The heading was not compared in its source with its evidence: " + note );
            changes.SelectedIndex = 2;
            ClickNamed( dialog, "TransformReject" );
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 1, 2, 4, 5 ] ) && CompareMarked( dialog, "TransformCompareAfter" ) == "</p>\n<p>",
                "Rejecting one join did not leave it as written in the compare" );

            CheckHeuristicsApplied( studio,
                dialog,
                command,
                baseline,
                2,
                [ ( "the old</p>\n<p>village", "the old village" ), ( "<p>* * *</p>", "<p>⁂</p>" ) ],
                ( "<p>CHAPTER 3</p>", "<h1>CHAPTER 3</h1>" ),
                ( "<p></p>\n", "" ) );
            CheckApplyUndoRedo( studio, first, second );
            studio.CloseTestSession();
        } );

        // Issue #452 (independently toggle and tune; off by default; scope/rollback): with heuristic processing switched on in the
        // print profile the review starts from the profile's rules, a rule's tuning is offered only while it runs, a scene break
        // replacement that cannot run refuses the preview with its reason, another option makes the preview stale, and Cancel
        // changes nothing.
        Test( "The OCR heuristics review starts from the profile's rules, offers tuning only for running rules, refuses invalid tuning and Cancel changes nothing",
            () =>
        {
            var studio = OpenHeuristicBooks();
            ShowPreparationRibbon( studio );
            Execute( studio, "print-heuristics-enable" );
            var ( baseline, dialog, command ) = OpenReview<OcrHeuristicsDialog>( studio, "print-heuristics" );
            var unwrap = Find<CheckBox>( dialog, "HeuristicUnwrap" );
            Check( Enum.GetValues<HeuristicRule>().All( rule => Find<CheckBox>( dialog, "Heuristic" + rule ).IsChecked == true )
                && Find<NumericUpDown>( dialog, "HeuristicUnwrapFactor" ).Value == ( decimal ) OcrHeuristicOptions.DefaultUnwrapFactor,
                "The review did not start from the rules and tuning the profile enables" );
            unwrap.IsChecked = false;
            Find<CheckBox>( dialog, "HeuristicSceneBreaks" ).IsChecked = false;
            Check( !Find<NumericUpDown>( dialog, "HeuristicUnwrapFactor" ).IsEnabled && !Find<TextBox>( dialog, "HeuristicSceneReplacement" ).IsEnabled,
                "The tuning of a rule that does not run was offered" );

            Find<CheckBox>( dialog, "HeuristicSceneBreaks" ).IsChecked = true;
            Find<TextBox>( dialog, "HeuristicSceneReplacement" ).Text = new string( '*', OcrHeuristicOptions.MaximumSceneReplacementLength + 1 );
            RunTransformDryRun( dialog );
            CheckRefusalCorrected( dialog,
                CoreErrorText.Format( PreparationText.HeuristicSceneReplacementInvalid, OcrHeuristicOptions.MaximumSceneReplacementLength ),
                Find<TextBox>( dialog, "HeuristicSceneReplacement" ),
                "",
                3 );
            unwrap.IsChecked = true;
            Check( PreparationPreviewStale( dialog ) && Find<TextBlock>( dialog, "HeuristicFindings" ).Text == "",
                "Another rule left the earlier preview to apply" );

            CheckReviewCanceled( studio, dialog, command, baseline );
            studio.CloseTestSession();
        } );

        // Issue #452 (no hidden mutation; scope/rollback): an invalid draft refuses the preview with its reason and stays as written,
        // a chapter edited after the preview refuses Apply unwritten, and without a Revision the command is unavailable, so the
        // read-only Original is never processed.
        Test( "The OCR heuristics review refuses an invalid draft and a chapter changed after the preview, and needs a Revision",
            () =>
        {
            var studio = OpenHeuristicBooks();
            var ( baseline, dialog, command ) = OpenReview<OcrHeuristicsDialog>( studio, "print-heuristics" );
            Find<CheckBox>( dialog, "HeuristicHeadings" ).IsChecked = true;
            CheckInvalidDraftRefusesPreview( studio, dialog, "second.xhtml" ).Discard();
            Find<CheckBox>( dialog, "HeuristicUnwrap" ).IsChecked = true;
            RunTransformDryRun( dialog );
            CheckStaleApplyRefused( studio, dialog, command, ( "dark", "black" ), baseline );
            studio.CloseTestSession();
            CheckReviewNeedsRevision( HeuristicBook(), "print-heuristics", "print-heuristics" );
        } );
    }

    private void EntityIndentReviewCheck()
    {
        // Issue #690 (transferred #452 acceptance: entity indent ... each rule reports before/after, allow acceptance/rejection; no
        // hidden mutation). Owner decision of 2026-12-10 on #690, replacing the inline-style expectation of a8406a3f: the review
        // previews each typed indent as the removal of its spaces, and Apply gives the paragraphs the same CSS indent through direct
        // formatting (a generated class in the override stylesheet, linked from the chapter) in one Undo step, never an inline
        // style, under the default validation profile, while the Original keeps its bytes.
        Test( "The OCR heuristics review replaces typed paragraph indents with a direct formatting class, not an inline style, in one Undo step",
            () =>
        {
            var studio = OpenBooks( FirstChapterBook( IndentedChapter ), FirstChapterBook( IndentedChapter ) );
            var ( first, second ) = TransformChapters( studio );
            var baseline = TransformBaseline( studio );
            var ( dialog, command ) = PreviewHeuristic( studio, HeuristicRule.EntityIndent );
            Check( ChangeRows( dialog ).SequenceEqual( [ HeuristicRow( 1, HeuristicRule.EntityIndent, "book.xhtml", "<p>&#160;&#160;&#160;&#160;", "<p>" ),
                HeuristicRow( 2, HeuristicRule.EntityIndent, "book.xhtml", "<p>&#160;&#160;&#160;&#160;", "<p>" ) ] )
                && Find<TextBlock>( dialog, "HeuristicFindings" ).Text == HeuristicFound( HeuristicRule.EntityIndent, 2 )
                && Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.PreparationSummary, 2, 1, 0 ),
                "The typed indents were not previewed as the removal of their spaces: " + string.Join( " | ", ChangeRows( dialog ) ) );

            InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
            var revision = studio.Session.Project.After!;
            var chapter = revision.GetDocumentSource( "book.xhtml" );
            var overrides = revision.Resources.Keys.Single( path => path.Contains( "bookproof-overrides", StringComparison.Ordinal ) );
            Check( !chapter.Contains( "&#160;", StringComparison.Ordinal ) && !chapter.Contains( " style=", StringComparison.Ordinal )
                && chapter.Split( "<p class=" ).Length == 3 && chapter.Contains( "bookproof-overrides", StringComparison.Ordinal )
                && Book.Decode( revision.Resources[ overrides ] ).Contains( "text-indent: 1em", StringComparison.Ordinal )
                && studio.Session.HistoryCount == baseline.History + 1 && Preserved( studio.Session.Project.Before!, baseline.Original )
                && studio.GlobalStatus.Text == UiText.Format( AutomationText.HeuristicsApplied, 2, 1 ),
                "Apply did not give the paragraphs a direct formatting indent in one step: " + chapter );
            CheckApplyUndoRedo( studio, first, second, "book.xhtml" );
            studio.CloseTestSession();
        } );
    }

    private void HeuristicRuleReviewChecks()
    {
        // Issue #690 (transferred #452 acceptance: headings/levels ... each rule reports before/after, allow acceptance/rejection; no
        // hidden mutation): the review offers Repair sequential heading levels as its own rule, previews a heading that skips a level
        // with the level that closes the gap, and Apply renames it with its ID kept as one step while the Original keeps its bytes.
        Test( "The OCR heuristics review repairs a skipped heading level with its ID kept and applies it as one Undo step",
            () => CheckRuleReview( HeuristicRule.RenumberHeadings, "<h1>Part</h1>\n<h3 id='c1'>Chapter</h3>\n<p>The story begins.</p>",
                ( "<h3 id='c1'>Chapter</h3>", "<h2 id='c1'>Chapter</h2>" ) ) );

        // Issue #690 (transferred #452 acceptance: italic patterns ... each rule reports before/after, allow acceptance/rejection; no
        // hidden mutation): the review offers Recognize italic patterns as its own rule, previews words between plain-text italic
        // markers as an italic element without the markers, and Apply writes it as one step while the Original keeps its bytes.
        Test( "The OCR heuristics review sets words between italic markers in italics and applies it as one Undo step",
            () => CheckRuleReview( HeuristicRule.Italicize, "<p>It was _very_ late and _truly_ dark.</p>", ( "_very_", "<i>very</i>" ),
                ( "_truly_", "<i>truly</i>" ) ) );
    }

    /// <summary>
    /// Opens the review over a first chapter holding <paramref name="body"/>, previews only <paramref name="rule"/>, checks that it
    /// proposes exactly <paramref name="changes"/> with high confidence, then applies them and checks the written chapter, one Undo
    /// and Redo.
    /// </summary>
    private void CheckRuleReview( HeuristicRule rule, string body, params ( string Before, string After )[] changes )
    {
        var studio = OpenBooks( FirstChapterBook( body ), FirstChapterBook( body ) );
        var ( first, second ) = TransformChapters( studio );
        var baseline = TransformBaseline( studio );
        var ( dialog, command ) = PreviewHeuristic( studio, rule );
        Check( ChangeRows( dialog ).SequenceEqual( changes.Select( ( change, index ) => HeuristicRow( index + 1, rule, "book.xhtml", change.Before, change.After ) ) )
            && Find<TextBlock>( dialog, "HeuristicFindings" ).Text == HeuristicFound( rule, changes.Length ),
            $"The {rule} proposals were not previewed with their before and after: " + string.Join( " | ", ChangeRows( dialog ) ) );
        CheckHeuristicsApplied( studio, dialog, command, baseline, 1, changes );
        CheckApplyUndoRedo( studio, first, second, "book.xhtml" );
        studio.CloseTestSession();
    }

    /// <summary>The navigation book whose first chapter holds the given body.</summary>
    private Book FirstChapterBook( string body )
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( body ) ) );
        return book;
    }

    /// <summary>Applies the accepted proposals in the given number of chapters and checks that exactly the given replacements were written as one step.</summary>
    private static void CheckHeuristicsApplied( StudioWindow studio, Window dialog, Task command, ReviewBaseline baseline, int documents, ( string Before, string After )[] inFirst,
        params ( string Before, string After )[] inSecond ) => CheckReviewApplied( studio,
            dialog,
            command,
            baseline,
            UiText.Format( AutomationText.HeuristicsApplied, inFirst.Length + inSecond.Length, documents ),
            inFirst,
            inSecond );

    /// <summary>Opens the OCR heuristics review with only the given rule switched on and previews it.</summary>
    private static ( Window Dialog, Task Command ) PreviewHeuristic( StudioWindow studio, HeuristicRule rule )
    {
        var ( _, dialog, command ) = OpenReview<OcrHeuristicsDialog>( studio, "print-heuristics" );
        Find<CheckBox>( dialog, "Heuristic" + rule ).IsChecked = true;
        RunTransformDryRun( dialog );
        return ( dialog, command );
    }

    private StudioWindow OpenHeuristicBooks() => OpenBooks( HeuristicBook(), HeuristicBook() );

    /// <summary>The navigation book whose chapters hold OCR damage: split paragraphs, a scene ornament, an unmarked chapter line and a blank paragraph.</summary>
    private Book HeuristicBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( FirstHeuristicChapter ) ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", TransformRuleSource( SecondHeuristicChapter ) ) );
        return book;
    }

    /// <summary>
    /// Switches on the four rules that find the fixture's OCR damage, unwrap, blank paragraphs, scene breaks and headings, with a
    /// scene marker in place of the thematic break, and previews them.
    /// </summary>
    private static void PreviewFixtureHeuristics( Window dialog )
    {
        foreach ( var rule in new[]
        {
            HeuristicRule.Unwrap, HeuristicRule.BlankParagraphs, HeuristicRule.SceneBreaks, HeuristicRule.Headings
        } )
        {
            Find<CheckBox>( dialog, "Heuristic" + rule ).IsChecked = true;
        }

        Find<TextBox>( dialog, "HeuristicSceneReplacement" ).Text = "⁂";
        RunTransformDryRun( dialog );
    }

    /// <summary>A rule with the high confidence every proposal of the fixture has, as a change row names it.</summary>
    private static string HeuristicKind( HeuristicRule rule ) => UiText.Format( AutomationText.HeuristicChangeKind, HeuristicRuleCaption( rule ), AutomationText.HeuristicConfidenceHigh );

    private static string HeuristicRow( int number, HeuristicRule rule, string path, string before, string after ) =>
        UiText.Format( AutomationText.TransformChangeAccepted, number, HeuristicKind( rule ), path, before, after );

    private static string HeuristicFound( HeuristicRule rule, int proposals ) => UiText.Format( AutomationText.HeuristicRuleFound, HeuristicRuleCaption( rule ), proposals );

    private static string HeuristicRuleCaption( HeuristicRule rule ) => rule switch
    {
        HeuristicRule.Unwrap => PrintSetupText.PrintSettingUnwrap,
        HeuristicRule.BlankParagraphs => PrintSetupText.PrintSettingBlankParas,
        HeuristicRule.SceneBreaks => PrintSetupText.PrintSettingSceneBreaks,
        HeuristicRule.EntityIndent => PrintSetupText.PrintSettingEntityIndent,
        HeuristicRule.RenumberHeadings => PrintSetupText.PrintSettingRenumberHeadings,
        HeuristicRule.Italicize => PrintSetupText.PrintSettingItalicize,
        _ => PrintSetupText.PrintSettingDetectHeadings
    };
}
