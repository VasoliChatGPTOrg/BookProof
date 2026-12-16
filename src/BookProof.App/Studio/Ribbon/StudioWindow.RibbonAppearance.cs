using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly RibbonChoiceValues _ribbonChoices = new();

    private Button AppearanceGallery() => _ribbonChoices.Appearance( UiText.ApplicationTheme, UiText.Caption,
        () => StudioAppearance.Current, ( id, title ) => Cmd( id, title ) );

    private void RegisterRibbonAppearance()
    {
        foreach ( var ( id, scheme ) in ReadingFields.Schemes )
        {
            _commandRouter.Register( id, () => ChooseReadingAsync( _runtime.Reading.Current with
            {
                Scheme = scheme
            } ) );
        }
        _commandRouter.Register( "reading-settings",
            async () =>
        {
            if ( await Dialogs.ReadingAsync( this, _runtime.Reading.Current, State.PresentationFor( State.ActiveSide ) ) is { } choice )
            {
                await ChooseReadingAsync( choice );
            }
        } );
    }

    private async Task ChooseReadingAsync( ReadingPreferences reading )
    {
        _runtime.Reading.Choose( reading );
        await RefreshAfterStructureChangeAsync();
    }

    private void RegisterColorCommands()
    {
        _commandRouter.Register( "color-default", () => ApplyCharacterStyleAsync( "color-default", CssProperties.Color, "inherit" ), InlineFormattingUnavailable );
        _commandRouter.Register( [ "custom-text-color", "custom-highlight" ],
            async id =>
        {
            var target = Selections.Capture();
            if ( await Dialogs.ColorAsync( this ) is { } color && ContentEdits.IsCurrent( target ) )
            {
                await ApplyCharacterStyleAsync( id, id == "custom-highlight" ? CssProperties.BackgroundColor : CssProperties.Color, color );
            }
        },
            _ => InlineFormattingUnavailable() );
    }
}
