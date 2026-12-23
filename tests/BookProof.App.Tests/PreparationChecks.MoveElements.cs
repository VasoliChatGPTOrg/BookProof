using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PreparationChecks
{
    // Issue #601 (preview both locations and the ids that move; refuse ambiguous targets explicitly; apply as one transaction
    // and Undo; real native preview): the Preparation ribbon's Move elements opens the move editor, whose dry run lists the
    // moved elements and their ids or the refusal, shows both locations of the chosen document's move, offers Apply only for a
    // plan no document refuses, and writes it as one step.
    [ AvaloniaFact( DisplayName = "Move elements previews the moved elements and their ids, refuses an ambiguous destination and applies a plan as one undoable step" ) ]
    public void MoveElementsEditor()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Move</title></head><body><section id='s1'><h2 id='t'>Title</h2></section><aside id='n'><p id='a'>Alpha</p><p id='b'>Beta</p></aside></body></html>" );
        var revision = Snapshot( studio.Session.Project.After! );
        var ( dialog, operation ) = OpenViewDialog<MoveElementsDialog>( studio, "print-move-elements" );
        PreviewMove( dialog, "aside p", "p" );
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.Apply ) );
        var comparison = Find<SelectableTextBlock>( dialog, "MoveLocations" );
        var rows = Find<ListBox>( dialog, "MoveFindings" ).Items.Cast<string>().ToArray();
        Assert.True( !apply.IsEnabled && rows.Single().Contains( AutomationText.MoveRefusalAmbiguous, StringComparison.Ordinal ), "An ambiguous destination was not refused: " + string.Join( " | ", rows ) );

        Find<TextBox>( dialog, "MoveDestination" ).Text = "section#s1";
        Dispatcher.UIThread.RunJobs();
        Assert.True( !apply.IsEnabled && string.IsNullOrEmpty( comparison.Text ), "An edited field kept the old preview or Apply" );
        Pump( ViewOf<MoveElementsDialog>( dialog ).PreviewAsync() );
        rows = [ .. Find<ListBox>( dialog, "MoveFindings" ).Items.Cast<string>() ];
        Assert.True( apply.IsEnabled && rows.Single() == UiText.Format( AutomationText.MoveFindingRow, "book.xhtml", "p#a, p#b", "section#s1", "a, b" ) && Preserved( studio.Session.Project.After!, revision ),
            "The dry run did not list the moved elements, their ids and the destination, or it changed the book: " + string.Join( " | ", rows ) );
        // Both locations of the move read together: the line it takes the elements from and the line it inserts them at.
        var locations = comparison.Text ?? "";
        Assert.True( locations.StartsWith( UiText.Format( AutomationText.AutomationLineRemoved, 1, "" ), StringComparison.Ordinal )
               && locations.Contains( "\n" + UiText.Format( AutomationText.AutomationLineAdded, 1, "" ), StringComparison.Ordinal )
               && locations.Contains( "<section id='s1'><h2 id='t'>Title</h2><p id='a'>Alpha</p><p id='b'>Beta</p></section>", StringComparison.Ordinal ),
            "The editor did not show the line the move takes from and the line it inserts at: " + locations );
        Pump( ViewOf<MoveElementsDialog>( dialog ).PreviewAsync() );
        Assert.True( apply.IsEnabled && comparison.Text == locations, "Repeating the preview did not restore the comparison for the same selected row" );
        SaveCapture( dialog, "move-elements.png" );
        InvokeTextDialogButton( dialog, ControlsText.Apply, operation );
        Settle( studio );
        var status = studio.GlobalStatus.Text;
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "<section id='s1'><h2 id='t'>Title</h2><p id='a'>Alpha</p><p id='b'>Beta</p></section>", StringComparison.Ordinal )
            && status == UiText.Format( AutomationText.MoveElementsApplied, 2, 1 ) && studio.Session.HistoryCount == 1,
            $"The move was not written as one step ({status})" );
        UndoRestoresBookAndCloses( studio, revision, "Undo did not restore the book" );
    }

    // Issue #601: deliver the queued field edits before invoking the native preview as a separate action. A field edit
    // that arrives after the preview has finished discards it, and nothing is then offered to apply or keep (TD-87, #640).
    private static void PreviewMove( Window dialog, string source, string destination )
    {
        Find<TextBox>( dialog, "MoveSource" ).Text = source;
        Find<TextBox>( dialog, "MoveDestination" ).Text = destination;
        Dispatcher.UIThread.RunJobs();
        Pump( ViewOf<MoveElementsDialog>( dialog ).PreviewAsync() );
    }
}
