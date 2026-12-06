namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> CharacterFormattingCommandIds = [ "clear-formatting", "copy-formatting", "apply-formatting" ];
    private InlineFormat? _copiedInlineFormatting;

    private Task CopyInlineFormattingAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "copy-formatting" ) )
            return;
        var input = CaptureContentSelection();
        var formats = await DescribeContentAsync( input, work, SourceInlineFormatting.Capture ).ConfigureAwait(false);
        if ( !work.IsCurrent || !CurrentContentSourceSelection( input ) )
            return;
        _copiedInlineFormatting = formats;
        GlobalStatus.Text = UiText.InlineFormattingCopied;
        UpdateContentCommands();
    } );

    private async Task ClearInlineFormattingAsync()
    {
        if ( CommandRefused( "clear-formatting" ) )
            return;
        await TransformContentAsync( SourceInlineFormatting.Clear, UiText.InlineFormattingCleared ).ConfigureAwait(false);
    }

    private async Task ApplyCopiedFormattingAsync()
    {
        if ( CommandRefused( "apply-formatting" ) )
            return;
        var formats = _copiedInlineFormatting!.Value;
        var profile = Session.Project.Profile;
        var version = Session.ChangeVersion;
        await TransformContentAsync( CaptureContentSelection(),
            ( source, anchor, active, ct ) => SourceInlineFormatting.Paint( source, anchor, active, formats, profile, ct ),
            UiText.CopiedFormattingApplied,
            () => Session.ChangeVersion == version ).ConfigureAwait(false);
    }

    private void RegisterCharacterFormattingCommands()
    {
        _commandRouter.Register( "clear-formatting", ClearInlineFormattingAsync, InlineFormattingUnavailable );
        _commandRouter.Register( "copy-formatting", CopyInlineFormattingAsync, ContentSelectionUnavailable );
        _commandRouter.Register( "apply-formatting", ApplyCopiedFormattingAsync,
            () => _copiedInlineFormatting is null ? UiText.CopyInlineFormattingFirst : InlineFormattingUnavailable() );
    }
}
