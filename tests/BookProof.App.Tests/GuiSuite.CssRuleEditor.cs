using Vipl.BookProof.Automation.Localization;


using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The Transform rules CSS tab (#455): the native CSS rule editor over the shared Core engine, opened from the Preparation
// ribbon, with its diagnostics, its dry run, the cascade before and after each change and the explicit Apply.
internal sealed partial class GuiSuite
{
    private void CssRuleEditorChecks()
    {
        // Issue #455 (ordered selectors and typed style operations; preview matched nodes and effective changes; errors/cancel;
        // explicit canonical transaction only; preserve original; malformed syntax; no mutation): the CSS rules command opens
        // the editor, which names an unusable selector and an unreadable operation, lists a dry run's changes with the tag
        // before and after, and writes only the accepted changes as one Undo step. A profile that forbids inline styles
        // refuses the apply whole under the existing edit-conformance policy, and Cancel changes nothing.
        // Issue #585 (clearer pre-Apply refusal for inline styles, the hint the #455 notes left open) changes one expectation:
        // under that profile the dry run's summary now also says that Apply will be refused; once the profile allows inline
        // styles the summary is the plain one again. The refusal on Apply and every other #455 assertion are unchanged.
        Test( "The CSS rule editor diagnoses selectors and operations, previews each style change in its tag and applies the accepted ones as one Undo step",
            () =>
        {
            var studio = OpenTransformBooks();
            var first = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var ( original, revision, history ) = TransformBaseline( studio );
            var ( dialog, command ) = OpenFromPreparationRibbon<CssRulesDialog>( studio, "print-css-rules" );
            CheckNewElementRule( dialog, "Pasusi", "CssRuleSelector" );
            Find<TextBox>( dialog, "CssRuleSelector" ).Text = "p";
            EnterRuleField( dialog, "CssRuleOperations", "text-align", CoreErrorText.Format( PreparationText.CssRuleOperationNotValid, "Pasusi", "text-align" ), "An unreadable operation was not named" );
            EnterRuleField( dialog, "CssRuleOperations", "text-align: right; text-indent: 0", "", "A complete rule was named as one that cannot run" );

            RunTransformDryRun( dialog );
            Check( DryRunLists( dialog, 6, UiText.Format( AutomationText.TransformDryRunNote, UiText.Format( AutomationText.CssRulesDryRunSummary, 6, 3, 2, 0 ), AutomationText.CssRulesInlineStylesRefused ) )
                && ChangeRows( dialog )[ 0 ] == UiText.Format( AutomationText.CssChangeAccepted, 1, "Pasusi", "book.xhtml", "p#a", "text-align", AutomationText.CssValueNone, "right" ),
                "The dry run did not list every style change: " + string.Join( " | ", ChangeRows( dialog ) ) );
            Check( Compares( dialog,
                "",
                " style=\"text-align: right; text-indent: 0\"",
                UiText.Format( AutomationText.CssCompareChange, 1, "Pasusi", "book.xhtml", AutomationText.TransformChangeStateAccepted, "text-align",
                    AutomationText.CssValueNone, UiText.Format( AutomationText.CssEffectiveValue, "right", AutomationText.CssSourceStyleAttribute ) ) ),
                "The first change was not compared in its tag with the cascade: " + Find<TextBlock>( dialog, "TransformCompareNote" ).Text );
            RejectSecondChange( studio, dialog, 5, 6, " style=\"text-align: right\"", revision, history );

            CheckInlineStylesRefusedThenPermitted( studio,
                dialog,
                command,
                UiText.Format( AutomationText.CssRulesApplied, 5, 2 ),
                () => Preserved( studio.Session.Project.After!, revision ) && studio.Session.HistoryCount == history && studio.CssTransformRules.Rules.Length == 1,
                "the rules" );
            var steps = studio.Session.HistoryCount;
            ( dialog, command ) = OpenViewDialog<CssRulesDialog>( studio, "print-css-rules" );
            Check( RuleRows( dialog ).SequenceEqual( [ "1. Pasusi" ] ) && Find<TextBox>( dialog, "CssRuleOperations" ).Text == "text-align: right; text-indent: 0",
                "The editor did not start from the kept rules" );
            RunTransformDryRun( dialog );
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.CssRulesDryRunSummary, 6, 3, 2, 0 ),
                "A profile that permits inline styles still warns that Apply will be refused" );
            Find<ListBox>( dialog, "TransformChanges" ).SelectedIndex = 1;
            ClickNamed( dialog, "TransformReject" );
            InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
            var written = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            Check( written == first.Replace( "<p id='a'>", "<p id='a' style=\"text-align: right\">", StringComparison.Ordinal ).Replace( "<p>Djordje", "<p style=\"text-align: right; text-indent: 0\">Djordje", StringComparison.Ordinal ),
                "Apply did not write exactly the accepted style changes: " + written );
            Check( studio.Session.HistoryCount == steps + 1 && Preserved( studio.Session.Project.Before!, original ) && studio.GlobalStatus.Text == UiText.Format( AutomationText.CssRulesApplied, 5, 2 ),
                "Apply was not one step or changed the Original: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == first, "One Undo did not restore the document" );

            ( dialog, command ) = OpenViewDialog<CssRulesDialog>( studio, "print-css-rules" );
            Find<TextBox>( dialog, "CssRuleSelector" ).Text = "h1";
            InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
            Check( studio.CssTransformRules.Rules.Single().Selector == "p" && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == first, "Cancel kept an edited rule or changed the book" );
        } );
    }
}
