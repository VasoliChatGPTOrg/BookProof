namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private StackPanel ListEditingControls() => Row( ListCommands.Definitions
        .Select( command => IconCommand( command.Id, UiText.Lookup( command.TitleKey ), command.Icon,
            checkable: command.Id is ListCommands.Bulleted or ListCommands.Numbered ) ).ToArray() );

    private async Task EditListAsync( ListTransform edit )
    {
        var input = Selections.Capture();
        if ( await ContentEdits.TransformAsync( input, edit.Apply, UiText.ListStructureUpdatedDraft, edit.IsCurrent ) && input.Design is not null )
        {
            Linked.HighlightDesignSelection( input.Source.Buffer, expandCaretElement: false );
        }
    }

    private void UpdateListToggleState()
    {
        var selection = ActiveListSelection();
        ShowCommandToggle( ListCommands.Bulleted, selection.Bulleted );
        ShowCommandToggle( ListCommands.Numbered, selection.Numbered );
    }

    private ListSelectionState ActiveListSelection()
    {
        if ( ActiveBuffer is not { Error: null } buffer || Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is null )
            return ListSelectionState.Empty;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var range = view.Selection ?? ( view.Position is { } caret ? new DocumentSelection( caret, caret ) : null );
        return range is null ? ListSelectionState.Empty : ListSelectionState.Read( Linked.SourceLocationModel( buffer ), range );
    }

    private void RegisterListCommands()
    {
        ContentControlsChanged += UpdateListToggleState;
        ListCommands commands = new( () => SessionParticipants?.Find<RichContentSession>(), ContentEditingUnavailable,
            () => ActiveListSelection().ItemsOnly, ProfileElementsUnavailable, UiText.Lookup );
        commands.Register( _commandRouter, EditListAsync );
    }
}
