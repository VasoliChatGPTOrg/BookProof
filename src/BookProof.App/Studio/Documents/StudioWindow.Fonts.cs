namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CharacterChoices FontControls => field ??= new( _names, Events, ApplyChosenCharactersAsync );

    private void RegisterFontCommands()
    {
        FontCommands commands = new( FontControls.StepSize, () => FontControls.SmallCapsShown, Characters.ApplyAsync, UpdateStyleInspector );
        commands.Register( _commandRouter, InlineFormattingUnavailable );
    }

    /// <summary>Applies a picked family or size; a refused or failed pick shows the selection's actual values again.</summary>
    private async Task ApplyChosenCharactersAsync( string command )
    {
        await ExecuteAsync( command );
        UpdateStyleInspector();
    }
}
