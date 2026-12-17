namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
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
        public void HistoryChanged() => window.UpdateCommandAvailability( [ BookNavigationCommands.Back, BookNavigationCommands.Forward ] );
    }

    private Grid BookNavigation( TreeView tree ) => ContentsPanel.Build( tree,
        IconCommand( BookNavigationCommands.Back, ReadingText.ContentsBack, "previous" ), IconCommand( BookNavigationCommands.Forward, ReadingText.ContentsForward, "next" ) );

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

    private void RegisterBookNavigation()
    {
        NoteNavigator navigator = new( () => _closed ? null : Session, Linked.SourceLocationModel,
            ( location, current ) => OpenExplorerLocationAsync( location, current ), message => GlobalStatus.Text = message );
        BookNavigationCommands commands = new( ContentsPanel, navigator );
        commands.Register( _commandRouter, ShowBookContentsAsync, ShowNotesAsync, () => PanelUnavailable( PanelToggles.NotesPane ), BookViewUnavailable );
        commands.RegisterLinks( _commandRouter, RibbonElement, ContextUnavailable, () => UiText.SelectMatchingDocumentObject );
        NavigationHost.HistoryChanged();
    }

    private async Task ShowBookContentsAsync()
    {
        await FocusToolAsync( WorkspaceDockingState.BookPane );
        ContentsPanel.ShowBookView( false );
        UpdateLayout();
        ContentsPanel.FocusEntry();
    }

    private async Task ShowNotesAsync()
    {
        await FocusToolAsync( PanelToggles.NotesPane );
        Notes.FocusSearch();
    }
}
