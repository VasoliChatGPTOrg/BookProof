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
            () => State.ActivePath is null || PdfFocused ? DocumentSurfacesText.NoDocumentSelected : null,
            RefreshAfterStructureChangeAsync,
            ( current, paper ) => Dialogs.ReadingAsync( this, current, paper ) );
        foreach ( var commands in _runtime.PresentationCommands )
        {
            commands.Register( _commandRouter, host );
        }
    }
}
