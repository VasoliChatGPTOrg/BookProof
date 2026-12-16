using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SourceBuffer? ActiveDraftBuffer => DraftCommands.ActiveDraft( Session, PdfFocused );

    private HistoryControls DraftHistory => field ??= new( () => Session, Events, ActivateRenderedSubview, ExecuteAsync, message => GlobalStatus.Text = message );

    private void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer )
    {
        var menu = new ContextMenu();
        DraftHistory.AddMenu( menu, buffer, EditorView.Design );
        var cut = new MenuItem
        {
            Header = UiText.Cut
        };
        var copy = new MenuItem
        {
            Header = UiText.Copy
        };
        var paste = new MenuItem
        {
            Header = ControlsText.PasteWithOptions
        };
        var all = new MenuItem
        {
            Header = UiText.SelectAll
        };
        cut.Click += ( _, _ ) => edit.Cut();
        copy.Click += ( _, _ ) => edit.Copy();
        paste.Click += ( _, _ ) => StartCommand( "paste" );
        all.Click += ( _, _ ) => edit.SelectAll();
        foreach ( var item in new[] { cut, copy, paste, all } )
        {
            menu.Items.Add( item );
        }

        var showCommands = AddDesignContextCommands( menu, () => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design ) );

        // The menu carries the action that shows its state, so the state can also be shown without a pointer.
        menu.Tag = ( Action ) ShowState;
        menu.Opening += ( _, _ ) => ShowState();

        edit.ContextMenu = menu;
        return;

        void ShowState()
        {
            cut.IsEnabled = !edit.IsReadOnly && edit.SelectionStart != edit.SelectionEnd;
            copy.IsEnabled = edit.SelectionStart != edit.SelectionEnd;
            paste.IsEnabled = !edit.IsReadOnly;
            showCommands();
        }
    }

    private async Task UndoOrRedoAsync( bool redo )
    {
        if ( CommandRefused( redo ? "redo" : "undo" ) )
            return;
        var buffer = ActiveDraftBuffer;
        if ( buffer is not null && Session.DescribeHistory( buffer, redo ).Scope == HistoryScope.Draft )
        {
            ActiveSourceCompletion?.Close();
            CaptureWorkspaceReading();
            var designFocused = _activeText?.IsKeyboardFocusWithin == true;
            await Session.StepHistoryAsync( buffer, redo );

            if ( !designFocused && State.ViewFor( buffer.Side, buffer.Path ).ActiveSubview == EditorView.Code && Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
            {
                Linked.CaptureCodeSelection( buffer, code, State.ViewFor( buffer.Side, buffer.Path ) );
            }

            if ( State.Editor == EditorView.Design || designFocused )
            {
                _focusRestoredDocument = designFocused;
                await RefreshAfterDraftEditAsync();
            }
            else
            {
                UpdateDocumentStatus();
                UpdateFileCommands();
            }
            GlobalStatus.Text = UiText.Format( UiText.DraftEditSharedCodeDesignHistoryCommittedBookUnchanged, redo ? UiText.Redid : UiText.Undid, buffer.Path );
            return;
        }
        await Session.StepHistoryAsync( buffer, redo );

        await RefreshAfterStructureChangeAsync();
    }

    private void UpdateHistoryCommands()
    {
        DraftHistory.Update( ActiveDraftBuffer, Commands, CommandUnavailable );
        UpdateHistoryPanel();
    }
}
