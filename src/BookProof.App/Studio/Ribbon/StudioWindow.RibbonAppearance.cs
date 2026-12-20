using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly RibbonChoiceValues _ribbonChoices = new();

    private Button AppearanceGallery() => _ribbonChoices.Appearance( UiText.ApplicationTheme, UiText.Caption,
        () => StudioAppearance.Current, ( id, title ) => Cmd( id, title ) );

    private void RegisterPresentationCommands()
    {
        PresentationHost host = new( () => State.PresentationFor( State.ActiveSide ),
            () => State.ActivePath is null || PdfFocused ? UiText.NoDocumentSelected : null,
            RefreshAfterStructureChangeAsync,
            ( current, paper ) => Dialogs.ReadingAsync( this, current, paper ) );
        foreach ( var commands in _runtime.PresentationCommands )
        {
            commands.Register( _commandRouter, host );
        }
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
