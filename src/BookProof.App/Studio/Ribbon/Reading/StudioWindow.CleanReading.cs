namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private sealed record ReadingSearch( WeakReference<EditingSession> Owner, BookSide Side, WeakReference<Book> Book, KeptSearch Search );

    private ReadingSearch? _searchBeforeCleanReading;

    private KeptSearch CurrentReadingSearch() => _findPanel.CurrentSearch;

    private CleanReadingView CleanView => field ??= new( this,
        () => new( Shell, Ribbon, _status.Root, DocumentTabs, DocumentHost ),
        () => Buttons.Keep( () => CleanReadingBar.Create( CommandTitle, ( id, label, icon, checkable ) => IconCommand( id, label, icon, checkable: checkable ) ) ),
        () => EditorMaximized,
        ToggleEditorMaximized,
        StartCommand,
        ( clean, message ) =>
        {
            ShowCommandToggle( ReadingNavigationCommands.Clean, clean );
            if ( clean )
            {
                // An empty query is a choice too. A clean screen may outlive its book or session.
                var side = State.ActiveSide;
                _searchBeforeCleanReading = Session.BookFor( side ) is { } book
                    ? new( new( Session ), side, new( book ), CurrentReadingSearch() )
                    : null;
                // The buttons of the bar are made for the first clean screen, after the last update of the commands.
                UpdateHistoryCommands();
                UpdateContentCommands();
                ShowActiveInkTool();
                ReadingControls.ShowReadingToggles();
            }
            else
            {
                var previous = _searchBeforeCleanReading;
                _searchBeforeCleanReading = null;
                CleanContents.Close();
                if ( previous is not null && previous.Side == State.ActiveSide && previous.Search != _findPanel.CurrentSearch &&
                    previous.Owner.TryGetTarget( out var owner ) && ReferenceEquals( owner, Session ) &&
                    previous.Book.TryGetTarget( out var book ) && ReferenceEquals( book, Session.BookFor( previous.Side ) ) &&
                    previous.Search != CurrentReadingSearch() )
                {
                    FindController.Restore( previous.Search );
                }
            }

            GlobalStatus.Text = message;
        } );

    internal bool CleanReading => CleanView.Active;

    internal bool CleanRibbonRevealed => CleanView.RibbonRevealed;
}
