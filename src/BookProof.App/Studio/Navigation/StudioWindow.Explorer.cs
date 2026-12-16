namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NotesPane = "notes";
    private const string ContentsBackCommand = "contents-back";
    private const string ContentsForwardCommand = "contents-forward";

    private BookNavigationHost NavigationHost => field ??= new( this );
    private BookContentsPanel ContentsPanel => field ??= new( NavigationHost );
    private NotesPanel Notes => field ??= new( NavigationHost );
    private ResourceExplorer Explorer => field ??= new( () => Session );

    private sealed class BookNavigationHost( StudioWindow window ) : IBookNavigationHost
    {
        public EditingSession Session => window.Session;
        public EventWork Events => window.Events;
        public bool IsClosed => window._closed;
        public bool IsRendering => window._rendering.Suppressed;
        public T Named<T>( string name, T control ) where T : Control => window.Named( name, control );
        public Task OpenAsync( object target ) => window.OpenExplorerLocationAsync( target );
        public void Report( Exception failure, string title ) => window.ShowOperationFailure( failure, title, UiText.CouldNotOpenResourceMessage );
        public void HistoryChanged() => window.UpdateCommandAvailability( [ ContentsBackCommand, ContentsForwardCommand ] );
    }

    private Grid BookNavigation( TreeView tree ) => ContentsPanel.Build( tree,
        IconCommand( ContentsBackCommand, UiText.ContentsBack, "previous" ), IconCommand( ContentsForwardCommand, UiText.ContentsForward, "next" ) );

    private void RefreshBookOutline()
    {
        using ( _rendering.Enter() )
        {
            RefreshBookExplorer();
        }
    }

    private void RefreshBookExplorer()
    {
        Explorer.Refresh( _navigation.Tree, _inspectedResource );
        if ( _inspectedResource is { } resourceSelection )
        {
            ShowResourceInspection( resourceSelection, false );
        }
        ContentsPanel.Refresh();
        Notes.Refresh();
    }

    private void RegisterContentsHistory()
    {
        _commandRouter.Register( ContentsBackCommand, () => ContentsPanel.NavigateHistoryAsync( true ), () => ContentsPanel.HistoryUnavailable( true ) );
        _commandRouter.Register( ContentsForwardCommand, () => ContentsPanel.NavigateHistoryAsync( false ), () => ContentsPanel.HistoryUnavailable( false ) );
        NavigationHost.HistoryChanged();
    }

    private void RegisterBookContents() => _commandRouter.Register( "book-contents",
        async () =>
    {
        await FocusToolAsync( WorkspaceDockingState.BookPane );
        ContentsPanel.ShowBookView( false );
        UpdateLayout();
        ContentsPanel.FocusEntry();
    } );

    private void RegisterNotesPanel() => _commandRouter.Register( "show-notes",
        async () =>
    {
        await FocusToolAsync( NotesPane );
        Notes.FocusSearch();
    }, () => PanelUnavailable( NotesPane ) );
}
