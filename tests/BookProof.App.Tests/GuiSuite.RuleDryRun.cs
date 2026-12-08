using Vipl.BookProof.App.Dialogs.Transforms;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #585 (per-rule dry run; rule order, disabled rules; preserve atomic apply/Undo): Dry run selected rule runs the
    // chosen rule alone over the text the rules before it leave unchanged, says so in the review, and Apply then writes only
    // that rule's accepted changes as one undoable step while every rule shown is kept. A full dry run afterwards runs all.
    private void RuleDryRunSelected() => Test( "Dry run selected rule runs one rule alone, says so, and Apply writes only its changes while every rule is kept",
        () =>
    {
        var studio = OpenRevisionSource( AutomationSource );
        var revision = Snapshot( studio.Session.Project.After! );
        var ( dialog, closing ) = OpenTextDialog<TransformRulesDialog>( studio, "print-add-rule" );
        EnterTransformRule( dialog, "First", "Alpha", "Gamma" );
        AddTransformRule( dialog, "Second", "Beta", "Delta" );
        var changes = Find<ListBox>( dialog, "TransformChanges" );
        var status = Find<TextBlock>( dialog, "TransformStatus" );

        RunTransformDryRun( dialog );
        Check( changes.ItemCount == 2 && !status.Text!.Contains( UiText.Format( UiText.TransformDryRunSelectedOnly, "Second" ), StringComparison.Ordinal ),
            "The full dry run did not run both rules: " + status.Text );

        ClickNamed( dialog, "TransformRuleDryRunSelected" );
        Pump( () => dialog.PreviewTask );
        Check( changes.ItemCount == 1 && status.Text!.EndsWith( UiText.Format( UiText.TransformDryRunSelectedOnly, "Second" ), StringComparison.Ordinal )
               && Find<Button>( dialog, "TransformApply" ).IsEnabled,
            "The selected rule did not run alone or the review does not say so: " + status.Text );

        InvokeTextDialogButton( dialog, UiText.TransformApply, closing );
        Settle( studio );
        var source = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        Check( source.Contains( "<p>Alpha one</p>", StringComparison.Ordinal ) && source.Contains( "<p>Delta two</p>", StringComparison.Ordinal ) && studio.Session.HistoryCount == 1
               && studio.TransformRules.Rules.Select( rule => rule.Name ).SequenceEqual( [ "First", "Second" ] ),
            "Apply did not write only the selected rule's change as one step while keeping both rules" );
        Execute( studio, "undo" );
        Check( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo, "Undo did not restore the book" );
        studio.CloseTestSession();
    } );

    // Issue #585 (unified V17 Text/CSS/HTML tabs; no duplicate editor): each rule editor shows the Text, CSS and HTML tabs with
    // its own kind chosen. Choosing another kind keeps the rules shown as the project's rules of the shown kind, applies nothing
    // and opens the chosen kind's editor within the same command, whose tab leads back to the rules kept.
    private void RuleKindTabsSwitch() => Test( "The rule editors' Text, CSS and HTML tabs keep the rules shown, apply nothing and open the chosen kind's editor",
        () =>
    {
        var studio = OpenRevisionSource( AutomationSource );
        var revision = Snapshot( studio.Session.Project.After! );
        var ( text, textClosing ) = OpenTextDialog<TransformRulesDialog>( studio, "print-add-rule" );
        Check( Find<ToggleButton>( text, "TransformRuleKindText" ).IsChecked == true && Find<ToggleButton>( text, "TransformRuleKindCss" ).IsChecked == false,
            "The text editor does not show its own tab chosen" );
        EnterTransformRule( text, "First", "Alpha", "Gamma" );
        ClickToggle( text, "TransformRuleKindCss" );
        WaitForUi( () => studio.OwnedWindows.OfType<CssRulesDialog>().Any(),
            () => "status " + studio.GlobalStatus.Text + "; windows " + string.Join( ",", studio.OwnedWindows.Select( w => w.GetType().Name ) ) + "; rules " + studio.TransformRules.Rules.Length );
        var css = studio.OwnedWindows.OfType<CssRulesDialog>().Single();
        Check( !studio.OwnedWindows.OfType<TransformRulesDialog>().Any() && Find<ToggleButton>( css, "TransformRuleKindCss" ).IsChecked == true
               && studio.TransformRules.Rules.Single() is { Name: "First", Pattern: "Alpha" } && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo,
            "Choosing the CSS tab did not keep the text rules and open the CSS editor without applying anything" );

        SaveCapture( css, "rule-kind-tabs.png" );
        ClickToggle( css, "TransformRuleKindText" );
        WaitForUi( () => studio.OwnedWindows.OfType<TransformRulesDialog>().Any() );
        var again = studio.OwnedWindows.OfType<TransformRulesDialog>().Single();
        Check( RuleRows( again ).SequenceEqual( [ UiText.Format( UiText.TransformRuleRow, 1, "First" ) ] ), "The text tab did not lead back to the rules kept: " + string.Join( " | ", RuleRows( again ) ) );
        again.Close();
        Pump( textClosing );
        Check( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo, "Switching tabs changed the book or the history" );
        studio.CloseTestSession();
        return;

        static void ClickToggle( Window dialog, string name ) => Find<ToggleButton>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
    } );
}
