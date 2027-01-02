namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // #709. Dismissing a comparison tab never detaches a project source or closes an editor.
    private ( BookSide Side, Book Source )? _dismissedBook;

    private bool CanDismissBook => !_closed && State.Mode == WorkMode.Compare && !PdfFocused && !FileWriteInProgress
        && !_closingDocument.Suppressed && BookTabs.ItemCount == 2;

    private Action? ActiveBookDismissal() => CanDismissBook && BookTabs.SelectedItem is TabItem tab ? () => DismissBook( tab ) : null;

    private void DismissBook( TabItem tab )
    {
        if ( !CanDismissBook || !BookTabs.Items.Contains( tab ) || tab.Tag is not BookSide side || Session.BookFor( side ) is not { } book )
            return;

        var other = BookTabs.Items.OfType<TabItem>().Single( item => item != tab );
        BookTabs.SelectedItem = other;
        if ( State.ActiveSide == side )
            return;

        _dismissedBook = ( side, book );
        UpdateBookTabs();
        UpdateDocumentStatus();
        other.Focus();
    }

    private bool RestoreDismissedTab => _dismissedBook is { } hidden && ( State.Mode != WorkMode.Compare || State.ActiveSide == hidden.Side
        || !ReferenceEquals( Session.BookFor( hidden.Side ), hidden.Source ) || Session.BookFor( State.ActiveSide ) is null );

    private void UpdateBookTabs()
    {
        _document.Documents.IsVisible = !BooksOnly;
        if ( RestoreDismissedTab )
        {
            _dismissedBook = null;
        }
        var sides = Enum.GetValues<BookSide>().Where( side => side != _dismissedBook?.Side
            && ( State.Mode == WorkMode.Compare || side == State.ActiveSide ) && Session.BookFor( side ) is not null ).ToArray();
        var existing = BookTabs.Items.OfType<TabItem>().ToArray();
        using ( _rendering.Enter() )
        {
            if ( existing.Select( tab => tab.Tag as BookSide? ).SequenceEqual( sides.Select( side => ( BookSide? ) side ) ) )
                return;
            var bySide = existing.Where( tab => tab.Tag is BookSide ).ToDictionary( tab => ( BookSide ) tab.Tag! );
            BookTabs.Items.Clear();
            foreach ( var side in sides )
            {
                BookTabs.Items.Add( bySide.GetValueOrDefault( side ) ?? BookTab( side ) );
            }
        }
    }

    private TabItem BookTab( BookSide side )
    {
        var tab = new TabItem
        {
            Classes = { StudioClasses.BookTab },
            Header = ChromeText( "", StudioClasses.DocumentTabTitle ),
            Tag = side
        };
        TabActions.AttachCloseButton( tab, button => Describe( button, UiText.Format( DocumentSurfacesText.Close, UiText.Caption( side ) ) ), () =>
        {
            DismissBook( tab );
            return Task.CompletedTask;
        } );
        WeakReference<Book>? requested = null;
        var menu = RibbonRenderer.CommandMenu( BookTabActions( side ), TargetUnavailable, SelectTarget );
        var dismiss = new MenuItem
        {
            Header = DocumentSurfacesText.CloseCurrentDocumentTab,
            Tag = DocumentTabCommands.Close
        };
        dismiss.Click += ( _, _ ) =>
        {
            if ( !TargetUnavailable() )
            {
                DismissBook( tab );
            }
        };
        menu.Opening += ( _, _ ) => dismiss.IsVisible = CanDismissBook;
        menu.Items.Add( dismiss );
        tab.ContextMenu = menu;
        return tab;

        bool SelectTarget()
        {
            if ( _closed || !BookTabs.Items.Contains( tab ) || Session.BookFor( side ) is not { } book )
                return false;

            requested = new( book );
            BookTabs.SelectedItem = tab;
            // Closing the menu should return focus to this book instead of reactivating the previous editor.
            tab.Focus();
            return true;
        }

        bool TargetUnavailable() => _closed || !tab.IsSelected || State.ActiveSide != side || requested is null
            || !requested.TryGetTarget( out var target ) || !ReferenceEquals( target, Session.BookFor( side ) );
    }

    private IEnumerable<( string Id, string Header )?> BookTabActions( BookSide side )
    {
        yield return ( "save", ShellText.SaveProject );
        yield return ( "save-project-as", ShellText.SaveProjectAs );
        yield return ( "save-project-copy", ShellText.SaveProjectCopy );
        yield return ( "project-properties", ShellText.ProjectProperties );
        // Reading and Print use the revision. Never silently switch books from the original's menu.
        if ( side != BookSide.Revision )
        {
            yield break;
        }
        foreach ( var ( kind, command, _ ) in Workspaces.Choices )
        {
            if ( kind is WorkspaceKind.Reading or WorkspaceKind.Print )
            {
                yield return ( command, CommandTitle( command ) );
            }
        }
    }

    private void UpdateBookTabStates()
    {
        if ( RestoreDismissedTab )
        {
            UpdateBookTabs();
        }
        using ( _rendering.Enter() )
        {
            var tabs = BookTabs.Items.OfType<TabItem>().ToArray();
            BookTabs.SelectedItem = PdfFocused ? null : tabs.FirstOrDefault( tab => tab.Tag is BookSide side && side == State.ActiveSide );
            foreach ( var tab in tabs )
            {
                if ( tab.Tag is not BookSide side || Session.BookFor( side ) is not { } book )
                    continue;
                var drafts = Session.Buffers.Where( buffer => buffer.Side == side && buffer.Modified ).ToArray();
                var title = UiText.Format( DocumentSurfacesText.BookTabIdentity, UiText.Caption( side ), book.Name );
                tab.Classes.Set( StudioClasses.DocumentTab, tabs.Length > 1 );
                Describe( tab, title );
                DocumentTabController.SetDocumentTabState( tab, title, side == BookSide.Original, drafts.Length > 0, drafts.Any( buffer => buffer.Error is not null ) );
            }
        }
    }
}
