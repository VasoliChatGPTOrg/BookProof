using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The draft that Undo and Redo step: that of the window in which the reader works, whatever the pane shows (#623), otherwise the active one.</summary>
    private SourceBuffer? ActiveDraftBuffer =>
        // The window of the last project stays open until the first pane of the next one is built.
        FloatingDocument.EditedDraft is { } edited && Session.Buffers.Contains( edited ) ? edited : DraftCommands.ActiveDraft( Session, PdfFocused );

    private HistoryControls DraftHistory => field ??= new( () => Session, Events, ActivateRenderedSubview, ExecuteAsync, message => GlobalStatus.Text = message );

    private void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer ) =>
        DraftHistory.AttachDesignMenu( edit, buffer, UiText.Lookup, AddDesignContextCommands );

    private async Task UndoOrRedoAsync( bool redo )
    {
        var buffer = ActiveDraftBuffer;
        var before = buffer?.Draft;
        await DraftHistory.StepAsync( buffer, redo, CommandRefused,
            PrepareDraftStep, CaptureHistorySelection, RefreshHistoryDesignAsync, RefreshHistoryCommands, RefreshAfterStructureChangeAsync );
        if ( buffer is not null && buffer.Draft != before && Session.Buffers.Contains( buffer ) )
        {
            Positions.RevealSelection( buffer );
        }
    }

    private bool PrepareDraftStep()
    {
        ActiveSourceCompletion?.Close();
        CaptureWorkspaceReading();
        return _activeText?.IsKeyboardFocusWithin == true;
    }

    private void CaptureHistorySelection( SourceBuffer buffer )
    {
        if ( Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
        {
            Linked.CaptureCodeSelection( buffer, code, State.ViewFor( buffer.Side, buffer.Path ) );
        }
    }

    private Task RefreshHistoryDesignAsync( bool focused )
    {
        Positions.FocusDocument = focused;
        return RefreshAfterDraftEditAsync();
    }

    private void RefreshHistoryCommands()
    {
        UpdateDocumentStatus();
        UpdateFileCommands();
    }

    private void UpdateHistoryCommands() => DraftHistory.Update( ActiveDraftBuffer, Commands, CommandUnavailable );
}
