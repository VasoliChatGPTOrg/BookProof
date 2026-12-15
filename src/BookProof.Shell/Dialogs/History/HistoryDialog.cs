using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Dialogs;

public enum HistoryDirection
{
    Undo, Redo
}

/// <summary>A read-only snapshot of both history levels; a chosen step is revalidated by the owning window.</summary>
public sealed class HistoryDialog : DialogView
{
    public HistoryDialog( HistoryOverview overview )
    {
        CanResize = true;
        Classes.Add( StudioClasses.HistoryDialog );
        Title = ShellText.History;
        var drafts = Forms.Register( "HistoryDrafts",
            new ListBox
            {
                ItemsSource = HistoryPresentation.DraftRows( overview ),
                Classes = { StudioClasses.HistoryDrafts }
            },
            ShellText.DraftHistory );
        var undo = StepButton( "HistoryUndo", HistoryDirection.Undo, overview.Undo.CanStep );
        var redo = StepButton( "HistoryRedo", HistoryDirection.Redo, overview.Redo.CanStep );
        Content = ChoiceForm(
            [
                DialogTitle( ShellText.History ),
                WrappedText( ShellText.HistoryPolicyHelp ),
                WrappedText( HistoryPresentation.Summary( overview ) ),
                Pair( ShellText.Undo, WrappedText( HistoryPresentation.Target( overview.Undo ) ), ShellText.Redo, WrappedText( HistoryPresentation.Target( overview.Redo ) ) )
            ],
            drafts,
            Forms.CancelButton(),
            undo,
            redo );
        SizeToContent = SizeToContent.Height;
    }

    private Button StepButton( string name, HistoryDirection direction, bool enabled )
    {
        var button = Forms.Register( name, new Button
        {
            Content = direction == HistoryDirection.Undo ? ShellText.Undo : ShellText.Redo,
            IsEnabled = enabled
        } );
        button.Click += ( _, _ ) => Close( direction );
        return button;
    }
}
