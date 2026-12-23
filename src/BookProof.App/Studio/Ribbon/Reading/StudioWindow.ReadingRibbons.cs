namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReadingFields ReadingControls => field ??= new( new ReadingFieldHost( this ) );

    private void RegisterReadingRibbonCommands()
    {
        ReadingNavigationCommands navigation = new( () => _closed ? null : Session, UiText.Lookup );
        navigation.Register( _commandRouter,
            new( ReadingControls.ToggleJustificationAsync,
                ReadingControls.TogglePageBreaksAsync,
                ReadingControls.PageBreaksUnavailable,
                location => OpenExplorerLocationAsync( location ),
                ReadingControls.ScrollToBoundary,
                ReadingControls.TurnScreen,
                message => GlobalStatus.Text = message,
                () => CleanView.Show( !CleanReading ) )
            {
                Go = location => Places.GoAsync( location )
            } );
    }

    private sealed class ReadingFieldHost( StudioWindow window ) : FeatureHost( window ), IReadingFieldHost
    {
        public ReadingPreferences Preferences => Window._runtime.Reading.Current;

        public INameScope Names => Window._names;

        public InkBrushCommands Ink => Window.InkBrush;

        public void RegisterRefresh( Action refresh ) => Window._ribbonChoices.OnRefresh( refresh );

        public ScrollViewer? Scroll( BookSide side ) => Window.Views[ side ].DesignScroll;

        public void EndReveal( BookSide side ) => Window.Positions.EndReveal( side );

        public Task ChooseReadingAsync( ReadingPreferences reading ) => Window._runtime.Reading.ChooseAsync( reading, Window.RefreshAfterStructureChangeAsync );

        public Task ChangeAnnotationDisplayAsync( Func<AnnotationDisplay, AnnotationDisplay> change ) => Window.Reader.ChangeAnnotationDisplayAsync( change );

        public void ShowCommandToggle( string id, bool active ) => Window.ShowCommandToggle( id, active );

        public IBrush AnnotationBrush( string color ) => Window.AnnotationBrush( color );

        public Button ChoiceTrigger( string label, Flyout flyout, Func<string> current ) => Window._ribbonChoices.Trigger( label, flyout, current );

        public Button Cmd( string id, string label, string? icon = null, bool checkable = false ) => Window.Cmd( id, label, icon, checkable: checkable );
    }
}
