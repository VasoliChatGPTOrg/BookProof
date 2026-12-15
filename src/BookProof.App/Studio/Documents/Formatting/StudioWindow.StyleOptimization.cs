using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _optimizingStyles = new();
    private readonly SuppressionScope _applyingDraftStyles = new();

    internal Task BackgroundStyleTask { get; private set; } = Task.CompletedTask;

    private DraftStyleOptimizer? StyleOptimizer => _sessionScope?.Find<DraftStyleOptimizer>();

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
            BackgroundStyleTask = QueueDraftStylesAsync( optimizer );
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
                RestoreCodeViewport( BookSide.Revision, State.ViewFor( BookSide.Revision, buffer.Path ).CodeReading );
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

    private Task OptimizeStylesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = StyleWorkflows.Capture();
        var path = State.ActiveSide == BookSide.Revision && context.Book.FindDocument( State.ActivePath ) is not null ? State.ActivePath : null;
        var content = path is not null && ContentEditingUnavailable() is null ? CaptureContentSelection() : null;
        var selected = content is not null && content.Range.Anchor != content.Range.Active;
        StyleOptimizer?.Reset();
        using ( _optimizingStyles.Enter() )
        {
            var settings = await Dialogs.StyleOptimizationOptionsAsync( this, path is not null, selected );
            if ( settings is null || !work.IsCurrent || !StyleWorkflows.IsCurrent( context ) )
                return;
            if ( settings.Scope == StyleOptimizationScope.Selection && ( !selected || content is null || !CurrentContentSourceSelection( content ) ) )
            {
                GlobalStatus.Text = FormattingText.BookStyleTargetChanged;
                return;
            }
            var target = selected && content is not null ? new CharacterTarget( content.Source.Buffer.Path, content.Source.Text, content.Range.Anchor, content.Range.Active ) : null;
            var request = new StyleOptimizationRequest( settings.Scope, settings.Mode, path, target );
            StyleOptimizationPreview preview;
            using ( Work.Begin( WorkKind.OptimizingStyles, FormattingText.OptimizationPreparing, _sourceEdits.Cancel ) )
            {
                preview = await Session.PreviewStyleOptimizationAsync( request, work.Token );
            }
            if ( !work.IsCurrent || !StyleWorkflows.IsCurrent( context ) )
                return;
            var choice = await Dialogs.StyleOptimizationPreviewAsync( this, preview );
            if ( choice is null || !work.IsCurrent )
                return;
            if ( !StyleWorkflows.IsCurrent( context ) || settings.Scope == StyleOptimizationScope.Selection && ( content is null || !CurrentContentSourceSelection( content ) ) )
            {
                GlobalStatus.Text = FormattingText.BookStyleTargetChanged;
                return;
            }
            CaptureWorkspaceReading();
            var files = await Session.ApplyStyleOptimizationAsync( preview, choice.SuggestionId, choice.Name, work.Token );
            if ( !work.IsCurrent || _closed || !ReferenceEquals( Session, context.Session ) )
                return;
            await StyleWorkflows.CompleteAsync( context, UiText.Format( FormattingText.OptimizationApplied, files.Length ), structureChanged: false );
        }
    } );
}
