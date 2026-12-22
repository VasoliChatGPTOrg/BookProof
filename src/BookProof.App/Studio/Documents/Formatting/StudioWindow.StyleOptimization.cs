using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DraftStylePass DraftStyles => field ??= new( FormattingAdapter );

    private void ObserveDraftStyles() => DraftStyles.Observe();

    private async Task OptimizeStylesAsync()
    {
        var content = FormattingAdapter.ActiveRevisionPath is not null && ContentEditingUnavailable() is null ? Selections.Capture() : null;
        using var pause = DraftStyles.Pause();
        StyleOptimizationWorkflow workflow = new( FormattingAdapter,
            ( document, selected ) => Dialogs.StyleOptimizationOptionsAsync( this, document, selected ),
            preview => Dialogs.StyleOptimizationPreviewAsync( this, preview ),
            () => Work.Begin( WorkKind.OptimizingStyles, FormattingText.OptimizationPreparing, _sourceEdits.Cancel ),
            CaptureWorkspaceReading );
        await workflow.RunAsync( content is null ? null : CharacterFormatting.Target( content ), () => content is not null && Selections.IsCurrent( content ) );
    }
}
