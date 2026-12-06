using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The OCR heuristics review (#452): the Preparation ribbon's Heuristic processing command over the Core heuristics, with each rule
// switched on and tuned on its own, every proposal previewed with its rule, confidence and evidence, and the explicit Apply.
internal sealed partial class GuiSuite
{
    private const string FirstHeuristicChapter = "<p>The night was dark and the road ran on toward the old</p>\n<p>village where nobody waited for him any more.</p>\n"
        + "<p>* * *</p>\n<p>Ноћ је била тамна, а пут је водио према старом</p>\n<p>селу у којем га нико више није чекао.</p>";
    private const string SecondHeuristicChapter = "<p>CHAPTER 3</p>\n<p>It was a cold morning when the story began.</p>\n<p></p>\n<p>The second paragraph of the morning.</p>";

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
                && Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.PreparationPreviewRequired && !Find<Button>( dialog, "TransformApply" ).IsEnabled,
                "The review did not open with every rule off while heuristic processing is off" );

            PreviewFixtureHeuristics( dialog );
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( UiText.PreparationSummary, 5, 2, 0 ) && ChangeRows( dialog ).Length == 5
                && ChangeRows( dialog ).Take( 2 ).SequenceEqual( [ HeuristicRow( 1, HeuristicRule.Unwrap, "book.xhtml", "</p>" + UiText.TransformLineBreakMarker + "<p>", " " ),
                    HeuristicRow( 2, HeuristicRule.SceneBreaks, "book.xhtml", "<p>* * *</p>", "<p>⁂</p>" ) ] )
                && ChangeRows( dialog )[ 3 ] == HeuristicRow( 4, HeuristicRule.Headings, "second.xhtml", "<p>CHAPTER 3</p>", "<h1>CHAPTER 3</h1>" ),
                "The preview did not list each proposal with its rule and confidence: " + string.Join( " | ", ChangeRows( dialog ) ) );
            Check( Find<TextBlock>( dialog, "HeuristicFindings" ).Text == string.Join( UiText.HeuristicFindingSeparator,
                HeuristicFound( HeuristicRule.SceneBreaks, 1 ), HeuristicFound( HeuristicRule.BlankParagraphs, 1 ), HeuristicFound( HeuristicRule.Headings, 1 ),
                HeuristicFound( HeuristicRule.Unwrap, 2 ) ),
                "The findings per rule were not stated: " + Find<TextBlock>( dialog, "HeuristicFindings" ).Text );
            Check( PreviewLeftUnchanged( studio, baseline ), "The preview changed the Revision, a draft or the history" );

            var changes = Find<ListBox>( dialog, "TransformChanges" );
            changes.SelectedIndex = 3;
            var note = Find<TextBlock>( dialog, "TransformCompareNote" ).Text ?? "";
            Check( note.StartsWith( UiText.Format( UiText.PreparationCompareChange, 4, HeuristicKind( HeuristicRule.Headings ), "second.xhtml", UiText.TransformChangeStateAccepted, "" ), StringComparison.Ordinal )
                && note.Contains( UiText.Format( UiText.HeuristicEvidenceFor, CoreErrorText.HeuristicEvidenceCapitals ), StringComparison.Ordinal )
                && CompareMarked( dialog, "TransformCompareBefore" ) == "<p>CHAPTER 3</p>" && CompareMarked( dialog, "TransformCompareAfter" ) == "<h1>CHAPTER 3</h1>",
                "The heading was not compared in its source with its evidence: " + note );
            changes.SelectedIndex = 2;
            ClickNamed( dialog, "TransformReject" );
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 1, 2, 4, 5 ] ) && CompareMarked( dialog, "TransformCompareAfter" ) == "</p>\n<p>",
                "Rejecting one join did not leave it as written in the compare" );

            CheckReviewApplied( studio,
                dialog,
                command,
                baseline,
                UiText.Format( UiText.HeuristicsApplied, 4, 2 ),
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
            Check( PreviewRefusedWith( dialog, CoreErrorText.Format( CoreErrorText.HeuristicSceneReplacementInvalid, OcrHeuristicOptions.MaximumSceneReplacementLength ) ),
                "A scene break replacement that cannot run did not refuse the preview: " + Find<TextBlock>( dialog, "TransformStatus" ).Text );

            Find<TextBox>( dialog, "HeuristicSceneReplacement" ).Text = "";
            RunTransformDryRun( dialog );
            Check( Find<Button>( dialog, "TransformApply" ).IsEnabled && ChangeRows( dialog ).Length == 3, "The corrected options did not preview: " + string.Join( " | ", ChangeRows( dialog ) ) );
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
    private static void PreviewFixtureHeuristics( OcrHeuristicsDialog dialog )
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
    private static string HeuristicKind( HeuristicRule rule ) => UiText.Format( UiText.HeuristicChangeKind, HeuristicRuleCaption( rule ), UiText.HeuristicConfidenceHigh );

    private static string HeuristicRow( int number, HeuristicRule rule, string path, string before, string after ) =>
        UiText.Format( UiText.TransformChangeAccepted, number, HeuristicKind( rule ), path, before, after );

    private static string HeuristicFound( HeuristicRule rule, int proposals ) => UiText.Format( UiText.HeuristicRuleFound, HeuristicRuleCaption( rule ), proposals );

    private static string HeuristicRuleCaption( HeuristicRule rule ) => rule switch
    {
        HeuristicRule.Unwrap => UiText.PrintSettingUnwrap,
        HeuristicRule.BlankParagraphs => UiText.PrintSettingBlankParas,
        HeuristicRule.SceneBreaks => UiText.PrintSettingSceneBreaks,
        _ => UiText.PrintSettingDetectHeadings
    };
}
