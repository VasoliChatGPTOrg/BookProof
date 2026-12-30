namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Control[] InlineFormattingControls() => ContentCommandControls( InlineFormattingCommands.ToggleIds.Concat( InlineFormattingCommands.CharacterIds ) );

    private CharacterFormatting Characters => field ??= new( FormattingAdapter );

    private string? InlineFormattingUnavailable() => Characters.RangeUnavailable();

    private void RegisterInlineFormattingCommands()
    {
        ContentControlsChanged += Characters.ShowScripts;
        Characters.Register( _commandRouter );
    }
}
