namespace Vipl.BookProof.App.Dialogs.History;

internal enum HistoryDirection
{
    Undo, Redo
}

/// <summary>A read-only snapshot of both history levels; a chosen step is revalidated by the owning window.</summary>
internal sealed class HistoryDialog : StudioDialog
{
    internal HistoryDialog( HistoryOverview overview )
    {
        Classes.Add( StudioClasses.HistoryDialog );
        Title = UiText.History;
        var drafts = Register( "HistoryDrafts",
            new ListBox
            {
                ItemsSource = HistoryPresentation.DraftRows( overview ),
                Classes = { StudioClasses.HistoryDrafts }
            },
            UiText.DraftHistory );
        var undo = StepButton( "HistoryUndo", HistoryDirection.Undo, overview.Undo.CanStep );
        var redo = StepButton( "HistoryRedo", HistoryDirection.Redo, overview.Redo.CanStep );
        Content = ChoiceForm(
            [
                DialogTitle( UiText.History ),
                WrappedText( UiText.HistoryPolicyHelp ),
                WrappedText( HistoryPresentation.Summary( overview ) ),
                Pair( UiText.Undo, WrappedText( HistoryPresentation.Target( overview.Undo ) ), UiText.Redo, WrappedText( HistoryPresentation.Target( overview.Redo ) ) )
            ],
            drafts,
            CancelButton(),
            undo,
            redo );
        SizeToContent = SizeToContent.Height;
    }

    private Button StepButton( string name, HistoryDirection direction, bool enabled )
    {
        var button = Register( name, new Button
        {
            Content = direction == HistoryDirection.Undo ? UiText.Undo : UiText.Redo,
            IsEnabled = enabled
        } );
        button.Click += ( _, _ ) => Close( direction );
        return button;
    }
}
