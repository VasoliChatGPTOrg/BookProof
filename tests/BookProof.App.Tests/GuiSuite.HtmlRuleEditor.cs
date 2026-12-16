using Vipl.BookProof.Automation.Localization;


using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The Transform rules HTML tab (#456): the native HTML rule editor over the shared Core engine, opened from the Preparation
// ribbon, with its diagnostics, its dry run, the start tag before and after each change and the explicit Apply.
internal sealed partial class GuiSuite
{
    private void HtmlRuleEditorChecks()
    {
        // Issue #456 (ordered CSS selectors or XPath with one structural operation; preview matched elements; malformed
        // selector and unsafe operation diagnosed; explicit transaction only; one Undo step; preserve the Original and ids;
        // Cancel changes nothing): the HTML rules command opens the editor, which names an unusable selector and an operation
        // that would add a script, lists a dry run's changes with the start tag before and after, and writes only the accepted
        // changes, start and end tag together, as one Undo step.
        Test( "The HTML rule editor diagnoses selectors and operations, previews each element change at its tag and applies the accepted ones as one Undo step",
            () =>
        {
            var studio = OpenTransformBooks();
            var ( original, revision, history ) = TransformBaseline( studio );
            var ( dialog, command ) = OpenFromPreparationRibbon<HtmlRulesDialog>( studio, "print-html-rules" );
            var first = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            var second = studio.Session.Project.After!.GetDocumentSource( "second.xhtml" );
            CheckNewElementRule( dialog, "Citati", "HtmlRuleSelector" );
            var unusable = CoreErrorText.Format( PreparationText.HtmlRuleOperationNotValid, "Citati" );
            EnterRuleField( dialog, "HtmlRuleSelector", "//h:p", unusable, "A rule without an operation was not named" );
            EnterRuleField( dialog, "HtmlRuleOperation", "script", unusable, "An operation that adds a script was not refused" );
            EnterRuleField( dialog, "HtmlRuleOperation", "blockquote", "", "A complete XPath rule was named as one that cannot run" );
            EnterRuleField( dialog, "HtmlRuleSelector", "p", "", "A complete selector rule was named as one that cannot run" );

            RunTransformDryRun( dialog );
            Check( DryRunLists( dialog, 3, UiText.Format( AutomationText.HtmlRulesDryRunSummary, 3, 3, 2, 0 ) )
                && ChangeRows( dialog )[ 1 ] == UiText.Format( AutomationText.HtmlChangeAccepted, 2, "Citati", "book.xhtml", "p", "<p>", "<blockquote>" ),
                "The dry run did not list every element change: " + string.Join( " | ", ChangeRows( dialog ) ) );
            Check( Compares( dialog, "<p id='a'>", "<blockquote id='a'>",
                UiText.Format( AutomationText.TransformCompareChange, 1, "Citati", "book.xhtml", AutomationText.TransformChangeStateAccepted ) ),
                "The first change was not compared at its start tag: " + Find<TextBlock>( dialog, "TransformCompareNote" ).Text );
            RejectSecondChange( studio, dialog, 2, 3, "<p>", revision, history );

            var renamedFirst = first.Replace( "<p id='a'>", "<blockquote id='a'>", StringComparison.Ordinal ).Replace( "крај.</p>", "крај.</blockquote>", StringComparison.Ordinal );
            var renamedSecond = second.Replace( "<p>", "<blockquote>", StringComparison.Ordinal ).Replace( "</p>", "</blockquote>", StringComparison.Ordinal );
            InvokeTextDialogButton( dialog, AutomationText.TransformApply, command );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == renamedFirst && studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) == renamedSecond,
                "Apply did not write exactly the accepted element changes: " + studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
            Check( studio.HtmlTransformRules.Rules.Length == 1 && studio.Session.HistoryCount == history + 1 && Preserved( studio.Session.Project.Before!, original )
                && studio.GlobalStatus.Text == UiText.Format( AutomationText.HtmlRulesApplied, 2, 2 ),
                "Apply was not one step, changed the Original or did not keep the rules: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( Preserved( studio.Session.Project.After!, revision ), "One Undo did not restore the documents" );

            ( dialog, command ) = OpenViewDialog<HtmlRulesDialog>( studio, "print-html-rules" );
            Check( RuleRows( dialog ).SequenceEqual( [ "1. Citati" ] ) && Find<TextBox>( dialog, "HtmlRuleOperation" ).Text == "rename to blockquote", "The editor did not start from the kept rules" );
            Find<TextBox>( dialog, "HtmlRuleSelector" ).Text = "h1";
            InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
            Check( Preserved( studio.Session.Project.After!, revision ) && studio.HtmlTransformRules.Rules.Single().Selector == "p", "Cancel kept an edited rule or changed the book" );
        } );
    }
}
