using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CharacterChoices FontControls => field ??= new( _names, Events, ApplyChosenCharactersAsync );

    private void RegisterFontCommands()
    {
        FontCommands commands = new( FontControls.StepSize, () => FontControls.SmallCapsShown, ApplyCharacterStyleAsync, UpdateStyleInspector );
        commands.Register( _commandRouter, InlineFormattingUnavailable );
    }

    /// <summary>Applies a picked family or size; a refused or failed pick shows the selection's actual values again.</summary>
    private async Task ApplyChosenCharactersAsync( string command )
    {
        await ExecuteAsync( command );
        UpdateStyleInspector();
    }

    /// <summary>
    /// Gives the selected text the family or size through the isolated direct-formatting stylesheet. Pending drafts
    /// commit with the change as one undoable transaction, and the selection keeps covering the same text.
    /// </summary>
    private Task ApplyCharacterStyleAsync( string command, string property, string value ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var input = Selections.Capture();
        var target = new CharacterTarget( input.Source.Buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active );
        SourceStructureResult result;
        try
        {
            result = await Session.ApplyCharacterStyleAsync( target, property, value, work.Token );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, DocumentSurfacesText.Font, FormattingText.CharacterFormattingCouldNotBeApplied );
            return;
        }
        await ContentEdits.ShowTransactionAsync( input, result, FormattingText.CharacterFormattingApplied );
    } );
}
