using Vipl.BookProof.App.Dialogs.Transforms;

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
}
