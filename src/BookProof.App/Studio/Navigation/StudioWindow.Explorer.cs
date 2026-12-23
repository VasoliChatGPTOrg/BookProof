namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private BookNavigationHost NavigationHost => field ??= new( this );

    private ReadingHistory Places => field ??= new( NavigationHost );

    private ReadingContents Contents => field ??= new( NavigationHost, Places );

    private BookContentsPanel ContentsPanel => field ??= new( NavigationHost, Contents );

    private NotesPanel Notes => field ??= new( NavigationHost, Places );

    private ResourceExplorer Explorer => field ??= new( () => Session );

    private sealed class BookNavigationHost( StudioWindow window ) : FeatureHost( window ), IBookNavigationHost
    {
        public T Named<T>( string name, T control ) where T : Control => Window.Named( name, control );

        public Task<bool> OpenAsync( object target, Func<bool>? mayRestore = null, bool goes = false ) => Window.BookLocations.OpenAsync( target, mayRestore, goes );

        public bool Reading( BookSide side ) => Window.Synchronizer.Reading.GetValueOrDefault( side );

        public ReadingPosition? Viewport( BookSide side ) => Window.Positions.Viewport( side );

        public DesignDocument Model( SourceBuffer buffer ) => Window.Linked.SourceLocationModel( buffer );

        public void Report( Exception failure, string title ) => Window.ShowOperationFailure( failure, title, UiText.CouldNotOpenResourceMessage );

        public void HistoryChanged() => Window.UpdateCommandAvailability( [ BookNavigationCommands.Back, BookNavigationCommands.Forward ] );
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
        var inspected = StructureEditor.InspectedResource;
        Explorer.Refresh( _navigation.Tree, inspected is null ? null : new( inspected.Side, inspected.Path ) );
        if ( inspected is not null )
        {
            StructureEditor.InspectResource( inspected, false );
        }
        Contents.Refresh();
        Notes.Refresh();
    }

    private void RegisterBookNavigation()
    {
        Action<string> report = message => GlobalStatus.Text = message;
        NoteNavigator navigator = new( () => _closed ? null : Session, Linked.SourceLocationModel, Places.GoAsync, report );
        BookNavigationCommands commands = new( Places, new( NavigationHost, Places, report ), navigator );
        commands.Register( _commandRouter, ShowBookContentsAsync, ShowNotesAsync, () => PanelUnavailable( PanelToggles.NotesPane ), BookViewUnavailable );
        commands.RegisterLinks( _commandRouter, RibbonElement, ContextUnavailable, () => ControlsText.SelectMatchingDocumentObject );
        Contents.Changed += _ribbonChoices.Refresh;
        NavigationHost.HistoryChanged();
    }

    /// <summary>The clean screen hides the panels, so there the contents open in front of the book.</summary>
    internal ContentsFlyout CleanContents => field ??= new( NavigationHost, Contents );

    /// <summary>The picker of the Reading ribbon names the section that is being read and opens the contents in front of the text.</summary>
    private Button ContentsPicker()
    {
        var picker = _ribbonChoices.Trigger( NavigationText.GoToContentsEntry, new ContentsFlyout( NavigationHost, Contents ),
            () => Contents.CurrentPath is [ .., var section ] ? section : ControlsText.Contents, false );
        picker.Classes.Add( StudioClasses.ContentsPicker );
        return picker;
    }

    private async Task ShowBookContentsAsync()
    {
        if ( CleanReading )
        {
            CleanContents.ShowAt( Commands.GetValueOrDefault( BookNavigationCommands.Book )?.FirstOrDefault( control => control.IsEffectivelyVisible ) ?? DocumentHost );
            return;
        }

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
