namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateBookTabs()
    {
        var sides = Enum.GetValues<BookSide>().Where( side => ( State.Mode == WorkMode.Compare || side == State.ActiveSide ) && Session.BookFor( side ) is not null ).ToArray();
        var existing = DocumentTabs.Items.OfType<TabItem>().ToArray();
        using ( _rendering.Enter() )
        {
            if ( !existing.Select( tab => tab.Tag as BookSide? ).SequenceEqual( sides.Select( side => ( BookSide? ) side ) ) )
            {
                var bySide = existing.Where( tab => tab.Tag is BookSide ).ToDictionary( tab => ( BookSide ) tab.Tag! );
                DocumentTabs.Items.Clear();
                foreach ( var side in sides )
                {
                    DocumentTabs.Items.Add( bySide.GetValueOrDefault( side ) ?? BookTab( side ) );
                }
            }
        }

        UpdateBookTabStates();
    }

    private TabItem BookTab( BookSide side )
    {
        var tab = new TabItem
        {
            Classes = { StudioClasses.BookTab },
            Header = ChromeText( "", StudioClasses.DocumentTabTitle ),
            Tag = side
        };
        var menu = RibbonRenderer.CommandMenu( BookTabActions( side ), () => _closed );
        menu.Opening += ( _, e ) =>
        {
            if ( _closed || !DocumentTabs.Items.Contains( tab ) || Session.BookFor( side ) is null )
            {
                e.Cancel = true;
                return;
            }

            DocumentTabs.SelectedItem = tab;
        };
        tab.ContextMenu = menu;
        return tab;
    }

    private IEnumerable<( string Id, string Header )?> BookTabActions( BookSide side )
    {
        yield return ( "save", ShellText.SaveProject );
        yield return ( "save-project-as", ShellText.SaveProjectAs );
        yield return ( "project-properties", ShellText.ProjectProperties );
        // Reading and Print use the revision. Never silently switch books from the original's menu.
        if ( side == BookSide.Revision )
        {
            foreach ( var ( kind, command, _ ) in Workspaces.Choices )
            {
                if ( kind is WorkspaceKind.Reading or WorkspaceKind.Print )
                {
                    yield return ( command, CommandTitle( command ) );
                }
            }
        }
    }

    private void UpdateBookTabStates()
    {
        using ( _rendering.Enter() )
        {
            var tabs = DocumentTabs.Items.OfType<TabItem>().ToArray();
            DocumentTabs.SelectedItem = PdfFocused ? null : tabs.FirstOrDefault( tab => tab.Tag is BookSide side && side == State.ActiveSide );
            foreach ( var tab in tabs )
            {
                if ( tab.Tag is not BookSide side || Session.BookFor( side ) is not { } book )
                    continue;
                var drafts = Session.Buffers.Where( buffer => buffer.Side == side && buffer.Modified ).ToArray();
                var title = UiText.Format( DocumentSurfacesText.BookTabIdentity, UiText.Caption( side ), book.Name );
                Describe( tab, title );
                DocumentTabController.SetDocumentTabState( tab, title, side == BookSide.Original, drafts.Length > 0, drafts.Any( buffer => buffer.Error is not null ) );
            }
        }
    }
}
