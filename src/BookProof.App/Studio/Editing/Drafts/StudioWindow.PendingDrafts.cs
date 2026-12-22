using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterDraftActions()
    {
        DraftCommands drafts = new( () => _closed ? null : WorkspaceSession, _fileWrites, () => _analysis.Validation, FileRules,
            () => PdfFocused, ContentEditingUnavailable, UiText.Lookup );
        PendingDraftActions pending = new( new PendingDraftHost( this ) );
        drafts.Register( _commandRouter, new( pending.ReviewAsync, ApplySelectedAsync, pending.ApplyAllAsync, RefreshAfterStructureChangeAsync, UndoOrRedoAsync ) );
        return;

        Task ApplySelectedAsync() => ContentEdits.RunDialogAsync( DraftCommands.Selected,
            ( context, work ) => pending.ApplySelectedAsync( context.Selection.Source.Buffer.Path, () => work.IsCurrent && ContentEdits.IsCurrent( context ), work.Token ) );
    }

    private sealed class PendingDraftHost( StudioWindow window ) : FeatureHost( window ), IPendingDraftHost
    {
        public Task<PendingDraftChoice?> PendingDraftsAsync( PendingChanges changes, string? activePath ) => Window.Dialogs.PendingDraftsAsync( Window, changes, activePath );

        public Task OpenDraftAsync( SourceBuffer draft )
        {
            if ( draft.Diagnostic is { } diagnostic )
                return Window.Navigator.OpenAsync( new SourceDiagnosticRow( draft, draft.Draft, diagnostic, draft.Modified ) );
            ActivateBookSource( BookSide.Revision, draft.Path );
            return Window.SetActiveEditorAsync( EditorView.Code );
        }
    }
}
