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

    private static TabItem BookTab( BookSide side ) => new()
    {
        Classes = { StudioClasses.BookTab },
        Header = ChromeText( "", StudioClasses.DocumentTabTitle ),
        Tag = side
    };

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
