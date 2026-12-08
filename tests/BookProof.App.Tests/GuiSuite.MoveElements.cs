using Vipl.BookProof.App.Dialogs.Transforms;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #601 (preview both locations and the ids that move; refuse ambiguous targets explicitly; apply as one transaction
    // and Undo; real native preview): the Preparation ribbon's Move elements opens the move editor, whose dry run lists the
    // moved elements and their ids or the refusal, offers Apply only for a plan no document refuses, and writes it as one step.
    private void MoveElementsEditor() => Test( "Move elements previews the moved elements and their ids, refuses an ambiguous destination and applies a plan as one undoable step",
        () =>
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Move</title></head><body><section id='s1'><h2 id='t'>Title</h2></section><aside id='n'><p id='a'>Alpha</p><p id='b'>Beta</p></aside></body></html>" );
        var revision = Snapshot( studio.Session.Project.After! );
        var ( dialog, operation ) = OpenTextDialog<MoveElementsDialog>( studio, "print-move-elements" );
        Find<TextBox>( dialog, "MoveSource" ).Text = "aside p";
        Find<TextBox>( dialog, "MoveDestination" ).Text = "p";
        Pump( dialog.PreviewAsync() );
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.Apply ) );
        var rows = Find<ListBox>( dialog, "MoveFindings" ).Items.Cast<string>().ToArray();
        Check( !apply.IsEnabled && rows.Single().Contains( UiText.MoveRefusalAmbiguous, StringComparison.Ordinal ), "An ambiguous destination was not refused: " + string.Join( " | ", rows ) );

        Find<TextBox>( dialog, "MoveDestination" ).Text = "section#s1";
        Check( !apply.IsEnabled, "Apply stayed offered for fields the dry run did not read" );
        Pump( dialog.PreviewAsync() );
        rows = [ .. Find<ListBox>( dialog, "MoveFindings" ).Items.Cast<string>() ];
        Check( apply.IsEnabled && rows.Single() == UiText.Format( UiText.MoveFindingRow, "book.xhtml", "p#a, p#b", "section#s1", "a, b" ) && Preserved( studio.Session.Project.After!, revision ),
            "The dry run did not list the moved elements, their ids and the destination, or it changed the book: " + string.Join( " | ", rows ) );
        InvokeTextDialogButton( dialog, UiText.Apply, operation );
        Settle( studio );
        var status = studio.GlobalStatus.Text;
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "<section id='s1'><h2 id='t'>Title</h2><p id='a'>Alpha</p><p id='b'>Beta</p></section>", StringComparison.Ordinal )
            && status == UiText.Format( UiText.MoveElementsApplied, 2, 1 ) && studio.Session.HistoryCount == 1,
            $"The move was not written as one step ({status})" );
        Execute( studio, "undo" );
        Check( !studio.Session.CanUndo && Preserved( studio.Session.Project.After!, revision ), "Undo did not restore the book" );
        studio.CloseTestSession();
    } );
}
