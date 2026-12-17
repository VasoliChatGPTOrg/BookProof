using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SourceBuffer? ActiveDraftBuffer => DraftCommands.ActiveDraft( Session, PdfFocused );

    private HistoryControls DraftHistory => field ??= new( () => Session, Events, ActivateRenderedSubview, ExecuteAsync, message => GlobalStatus.Text = message );

    private void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer ) =>
        DraftHistory.AttachDesignMenu( edit, buffer, UiText.Lookup, AddDesignContextCommands );

    private Task UndoOrRedoAsync( bool redo ) => DraftHistory.StepAsync( ActiveDraftBuffer, redo, CommandRefused,
        PrepareDraftStep, CaptureHistorySelection, RefreshHistoryDesignAsync, RefreshHistoryCommands, RefreshAfterStructureChangeAsync );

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
