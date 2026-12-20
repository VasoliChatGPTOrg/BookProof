using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReadingFields ReadingControls => field ??= new( new ReadingFieldHost( this ) );

    private Control CreateReadingField( RibbonFieldKind kind ) => ReadingControls.CreateReadingField( kind );

    private void ShowReadingToggles() => ReadingControls.ShowReadingToggles();

    private void RegisterReadingRibbonCommands()
    {
        ReadingNavigationCommands navigation = new( () => _closed ? null : Session, UiText.Lookup );
        navigation.Register( _commandRouter,
            new( ReadingControls.ToggleJustificationAsync, location => OpenExplorerLocationAsync( location ),
                ReadingControls.ScrollToBoundary, ReadingControls.ReadScreen, message => GlobalStatus.Text = message, () => CleanView.Show( !CleanReading ) ) );
    }

    private sealed class ReadingFieldHost( StudioWindow window ) : IReadingFieldHost
    {
        public WorkspaceState State => window.State;

        public ReadingPreferences Preferences => window._runtime.Reading.Current;

        public INameScope Names => window._names;

        public void RegisterRefresh( Action refresh ) => window._ribbonChoices.OnRefresh( refresh );

        public ScrollViewer? Scroll( BookSide side ) => window.Views[ side ].DesignScroll;

        public Task ChooseReadingAsync( ReadingPreferences reading ) => window._runtime.Reading.ChooseAsync( reading, window.RefreshAfterStructureChangeAsync );

        public Task ChangeAnnotationDisplayAsync( Func<AnnotationDisplay, AnnotationDisplay> change ) => window.Reader.ChangeAnnotationDisplayAsync( change );

        public void ShowCommandToggle( string id, bool active ) => window.ShowCommandToggle( id, active );

        public IBrush AnnotationBrush( string color ) => window.AnnotationBrush( color );

        public Button ChoiceTrigger( string label, Flyout flyout, Func<string> current ) => window._ribbonChoices.Trigger( label, flyout, current );

        public Button Cmd( string id, string label, string? icon = null, bool checkable = false ) => window.Cmd( id, label, icon, checkable: checkable );
    }
}
