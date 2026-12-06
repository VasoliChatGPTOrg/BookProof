namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string OptimizeStylesCommand = "optimize-styles";
    private readonly SuppressionScope _optimizingStyles = new();
    private readonly SuppressionScope _applyingDraftStyles = new();

    internal Task BackgroundStyleTask { get; private set; } = Task.CompletedTask;

    private async Task QueueDraftStylesAsync()
    {
        try
        {
            await _runtime.StyleOptimizer.QueueAsync( Session, ApplyDraftStyles ).ConfigureAwait(false);
        }
        catch ( Exception error )
        {
            if ( !_closed )
            {
                ShowOperationFailure( error, UiText.OptimizeStyles );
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
        var context = CaptureStyleManagement();
        var path = State.ActiveSide == BookSide.Revision && context.Book.FindDocument( State.ActivePath ) is not null ? State.ActivePath : null;
        var content = path is not null && ContentEditingUnavailable() is null ? CaptureContentSelection() : null;
        var selected = content is not null && content.Range.Anchor != content.Range.Active;
        _runtime.StyleOptimizer.Reset();
        using ( _optimizingStyles.Enter() )
        {
            var settings = await Dialogs.StyleOptimizationOptionsAsync( this, path is not null, selected ).ConfigureAwait(false);
            if ( settings is null || !work.IsCurrent || !StyleManagementCurrent( context ) )
                return;
            if ( settings.Scope == StyleOptimizationScope.Selection && ( !selected || content is null || !CurrentContentSourceSelection( content ) ) )
            {
                GlobalStatus.Text = UiText.BookStyleTargetChanged;
                return;
            }
            var target = selected && content is { } text ? new CharacterTarget( text.Source.Buffer.Path, text.Source.Text, text.Range.Anchor, text.Range.Active ) : null;
            var request = new StyleOptimizationRequest( settings.Scope, settings.Mode, path, target );
            StyleOptimizationPreview preview;
            using ( Work.Begin( WorkKind.OptimizingStyles, UiText.OptimizationPreparing, _sourceEdits.Cancel ) )
            {
                preview = await Session.PreviewStyleOptimizationAsync( request, work.Token ).ConfigureAwait(false);
            }
            if ( !work.IsCurrent || !StyleManagementCurrent( context ) )
                return;
            var choice = await Dialogs.StyleOptimizationPreviewAsync( this, preview ).ConfigureAwait(false);
            if ( choice is null || !work.IsCurrent )
                return;
            if ( !StyleManagementCurrent( context ) || settings.Scope == StyleOptimizationScope.Selection && ( content is null || !CurrentContentSourceSelection( content ) ) )
            {
                GlobalStatus.Text = UiText.BookStyleTargetChanged;
                return;
            }
            CaptureWorkspaceReading();
            var files = await Session.ApplyStyleOptimizationAsync( preview, choice.SuggestionId, choice.Name, work.Token ).ConfigureAwait(false);
            if ( !work.IsCurrent || _closed || !ReferenceEquals( Session, context.Session ) )
                return;
            await CompleteStyleManagementAsync( context, UiText.Format( UiText.OptimizationApplied, files.Length ), captureLocations: false ).ConfigureAwait(false);
        }
    } );
}
