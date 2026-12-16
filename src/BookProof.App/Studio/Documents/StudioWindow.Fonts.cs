using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CharacterChoices FontControls => field ??= new( _names, Events, ApplyChosenCharactersAsync );

    private void RegisterFontCommands()
    {
        _commandRouter.RegisterPrefix( CharacterChoices.FontFamilyCommandPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.FontFamily, CharacterStyles.FamilyValue( command[ CharacterChoices.FontFamilyCommandPrefix.Length .. ] ) ),
            InlineFormattingUnavailable );
        _commandRouter.RegisterPrefix( CharacterChoices.FontSizeCommandPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.FontSize, command[ CharacterChoices.FontSizeCommandPrefix.Length .. ] ),
            InlineFormattingUnavailable );
        _commandRouter.Register( [ "font-size-increase", "font-size-decrease" ],
            async command =>
        {
            await ApplyCharacterStyleAsync( command, CssProperties.FontSize, FontControls.StepSize( command == "font-size-increase" ) );
            UpdateStyleInspector();
        },
            _ => InlineFormattingUnavailable() );
        _commandRouter.Register( "small-caps",
            async () =>
        {
            await ApplyCharacterStyleAsync( "small-caps", CssProperties.FontVariantCaps, FontControls.SmallCapsShown ? "normal" : CharacterChoices.SmallCapsValue );
            UpdateStyleInspector();
        },
            InlineFormattingUnavailable );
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
        await ShowContentTransactionAsync( input, result, FormattingText.CharacterFormattingApplied );
    } );
}
