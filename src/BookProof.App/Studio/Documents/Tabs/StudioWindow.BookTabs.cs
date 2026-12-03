namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateBookTabs()
    {
        var sides = Enum.GetValues<BookSide>().Where( side => Session.BookFor( side ) is not null ).ToArray();
        var existing = DocumentTabs.Items.OfType<TabItem>().ToArray();
        var rendering = _rendering;
        _rendering = true;
        try
        {
            if ( !existing.Select( tab => tab.Tag ).SequenceEqual( sides.Cast<object>() ) )
            {
                var bySide = existing.Where( tab => tab.Tag is BookSide ).ToDictionary( tab => ( BookSide ) tab.Tag! );
                DocumentTabs.Items.Clear();
                foreach ( var side in sides )
                {
                    DocumentTabs.Items.Add( bySide.GetValueOrDefault( side ) ?? BookTab( side ) );
                }
            }
        }
        finally
        {
            _rendering = rendering;
        }

        UpdateBookTabStates();
    }

    private TabItem BookTab( BookSide side )
    {
        var book = Session.BookFor( side )!;
        var tab = new TabItem
        {
            Classes = { "studio-book-tab" },
            Header = ChromeText( "", "document-tab-title" ),
            Tag = side
        };
        Describe( tab, UiText.Format( UiText.BookTabIdentity, SideCaption( side ), book.Name ) );
        return tab;
    }

    private void UpdateBookTabStates()
    {
        var rendering = _rendering;
        _rendering = true;
        try
        {
            foreach ( var tab in DocumentTabs.Items.OfType<TabItem>() )
            {
                if ( tab.Tag is not BookSide side || Session.BookFor( side ) is not { } book )
                    continue;
                var drafts = Session.Buffers.Where( buffer => buffer.Side == side && buffer.Modified ).ToArray();
                var title = UiText.Format( UiText.BookTabIdentity, SideCaption( side ), book.Name );
                SetDocumentTabState( tab, title, side == BookSide.Original, drafts.Length > 0, drafts.Any( buffer => buffer.Error is not null ) );
                tab.IsSelected = !_pdfFocused && State.ActiveSide == side;
            }
        }
        finally
        {
            _rendering = rendering;
        }
    }
}
