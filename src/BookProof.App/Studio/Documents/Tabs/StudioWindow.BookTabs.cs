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
        var book = Session.BookFor( side )!;
        var tab = new TabItem
        {
            Classes = { StudioClasses.BookTab },
            Header = ChromeText( "", StudioClasses.DocumentTabTitle ),
            Tag = side
        };
        Describe( tab, UiText.Format( DocumentSurfacesText.BookTabIdentity, UiText.Caption( side ), book.Name ) );
        return tab;
    }

    private void UpdateBookTabStates()
    {
        using ( _rendering.Enter() )
        {
            foreach ( var tab in DocumentTabs.Items.OfType<TabItem>() )
            {
                if ( tab.Tag is not BookSide side || Session.BookFor( side ) is not { } book )
                    continue;
                var drafts = Session.Buffers.Where( buffer => buffer.Side == side && buffer.Modified ).ToArray();
                var title = UiText.Format( DocumentSurfacesText.BookTabIdentity, UiText.Caption( side ), book.Name );
                DocumentTabController.SetDocumentTabState( tab, title, side == BookSide.Original, drafts.Length > 0, drafts.Any( buffer => buffer.Error is not null ) );
                tab.IsSelected = !PdfFocused && State.ActiveSide == side;
            }
        }
    }
}
