using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private InlineFormat? _copiedInlineFormatting;

    private Task CopyInlineFormattingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( InlineFormattingCommands.Copy ) )
            return;
        var input = Selections.Capture();
        var formats = await SourceContentEdits.DescribeAsync( input, work, SourceInlineFormatting.Capture );
        if ( !work.IsCurrent || !Selections.IsCurrent( input ) )
            return;
        _copiedInlineFormatting = formats;
        GlobalStatus.Text = FormattingText.InlineFormattingCopied;
        UpdateContentCommands();
    } );

    private async Task ClearInlineFormattingAsync()
    {
        if ( CommandRefused( InlineFormattingCommands.Clear ) )
            return;
        await ContentEdits.TransformAsync( SourceInlineFormatting.Clear, FormattingText.InlineFormattingCleared );
    }

    private async Task ApplyCopiedFormattingAsync()
    {
        if ( CommandRefused( InlineFormattingCommands.Apply ) )
            return;
        var formats = _copiedInlineFormatting!.Value;
        var profile = Session.Project.Profile;
        var version = Session.ChangeVersion;
        await ContentEdits.TransformAsync( Selections.Capture(),
            ( source, anchor, active, ct ) => SourceInlineFormatting.Paint( source, anchor, active, formats, profile, ct ),
            FormattingText.CopiedFormattingApplied,
            () => Session.ChangeVersion == version );
    }
}
