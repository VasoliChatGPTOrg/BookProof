using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _optimizingStyles = new();
    private readonly SuppressionScope _applyingDraftStyles = new();

    // Window: the latest queued style pass; the settled wait takes it (TD-87, #640).
    private Task _draftStylePass = Task.CompletedTask;

    private DraftStyleOptimizer? StyleOptimizer => SessionParticipants?.Find<DraftStyleOptimizer>();

    private void ObserveDraftStyles()
    {
        if ( StyleOptimizer is { } optimizer )
        {
            optimizer.RefreshRequested += QueueDraftStyles;
        }
    }

    private void QueueDraftStyles()
    {
        if ( !_closed && !_optimizingStyles.Suppressed && !_applyingDraftStyles.Suppressed && StyleOptimizer is { } optimizer )
        {
            _draftStylePass = QueueDraftStylesAsync( optimizer );
        }
    }

    private async Task QueueDraftStylesAsync( DraftStyleOptimizer optimizer )
    {
        try
        {
            await optimizer.QueueAsync( ApplyDraftStyles );
        }
        catch ( Exception error )
        {
            if ( !_closed && ReferenceEquals( StyleOptimizer, optimizer ) )
            {
                ShowOperationFailure( error, FormattingText.OptimizeStyles );
            }
        }
    }

    private bool ApplyDraftStyles( DraftStyleOptimization result )
    {
        if ( _closed || FileWriteInProgress || CommandExecuting || _optimizingStyles.Suppressed || _inputGate.IsLocked )
            return false;
        CaptureWorkspaceReading();
        var buffer = Session.FindBuffer( BookSide.Revision, result.File.Path );
        // A Design editor retains DOM node identities while typing. Its pending cleanup is adopted with Apply instead.
        if ( buffer is not null && Views[ BookSide.Revision ].HasCurrentDesign( buffer )
            && State.ViewFor( BookSide.Revision, buffer.Path ).ActiveSubview == EditorView.Design )
            return false;
        var editor = buffer is null ? null : Views[ BookSide.Revision ].Editors.GetValueOrDefault( buffer.Path );
        var selection = editor is null ? default : SourceSelection.Capture( editor );
        using ( _applyingDraftStyles.Enter() )
        {
            if ( !Session.ApplyDraftStyleOptimization( result ) )
                return false;
            if ( editor is not null && buffer is not null && Views.IsCurrent( buffer, editor ) )
            {
                new SourceSelection( result.File.MapOffset( selection.Anchor ), result.File.MapOffset( selection.Active ) ).Restore( editor );
                Linked.RestoreCodeViewport( BookSide.Revision, State.ViewFor( BookSide.Revision, buffer.Path ).CodeReading );
            }
            RefreshOptimizationSelection( result.File.Path );
            UpdateDocumentStatus();
            UpdateStyleInspector();
            return true;
        }
    }

    private void RefreshOptimizationSelection( string path )
    {
        if ( StyleSelection is { Side: BookSide.Revision } selected && selected.Path == path )
        {
            StyleSelection = selected with
            {
                Revision = Session.Open( BookSide.Revision, path ).Revision
            };
        }
    }

    private async Task OptimizeStylesAsync()
    {
        var content = FormattingAdapter.ActiveRevisionPath is not null && ContentEditingUnavailable() is null ? Selections.Capture() : null;
        var selection = content is null ? null : new CharacterTarget( content.Source.Buffer.Path, content.Source.Text, content.Range.Anchor, content.Range.Active );
        StyleOptimizer?.Reset();
        using var pause = _optimizingStyles.Enter();
        StyleOptimizationWorkflow workflow = new( FormattingAdapter,
            ( document, selected ) => Dialogs.StyleOptimizationOptionsAsync( this, document, selected ),
            preview => Dialogs.StyleOptimizationPreviewAsync( this, preview ),
            () => Work.Begin( WorkKind.OptimizingStyles, FormattingText.OptimizationPreparing, _sourceEdits.Cancel ),
            CaptureWorkspaceReading );
        await workflow.RunAsync( selection, () => content is not null && Selections.IsCurrent( content ) );
    }
}
