using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private InlineFormat? _copiedInlineFormatting;

    private Task CopyInlineFormattingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( InlineFormattingCommands.Copy ) )
            return;
        var input = CaptureContentSelection();
        var formats = await DescribeContentAsync( input, work, SourceInlineFormatting.Capture );
        if ( !work.IsCurrent || !CurrentContentSourceSelection( input ) )
            return;
        _copiedInlineFormatting = formats;
        GlobalStatus.Text = FormattingText.InlineFormattingCopied;
        UpdateContentCommands();
    } );

    private async Task ClearInlineFormattingAsync()
    {
        if ( CommandRefused( InlineFormattingCommands.Clear ) )
            return;
        await TransformContentAsync( SourceInlineFormatting.Clear, FormattingText.InlineFormattingCleared );
    }

    private async Task ApplyCopiedFormattingAsync()
    {
        if ( CommandRefused( InlineFormattingCommands.Apply ) )
            return;
        var formats = _copiedInlineFormatting!.Value;
        var profile = Session.Project.Profile;
        var version = Session.ChangeVersion;
        await TransformContentAsync( CaptureContentSelection(),
            ( source, anchor, active, ct ) => SourceInlineFormatting.Paint( source, anchor, active, formats, profile, ct ),
            FormattingText.CopiedFormattingApplied,
            () => Session.ChangeVersion == version );
    }
}
