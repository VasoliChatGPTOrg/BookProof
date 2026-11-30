namespace BookProof.App.Shell.Panels;

/// <summary>The bookmarks tool: the project's bookmarks in the order they were added, with the selected one kept across refreshes.</summary>
internal sealed class BookmarksPanel
{
    private readonly ListBox _list;

    internal Control Content { get; }

    internal BookBookmark? Selected => ( _list.SelectedItem as ViewChoice<BookBookmark> )?.Value;

    internal BookmarksPanel( INameScope names, Action reveal, Action selectionChanged, params Control[] actions )
    {
        _list = RegisterControl( names, "StudioBookmarks", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        } );
        StudioControls.Describe( _list, UiText.RibbonBookmarks );
        _list.DoubleTapped += ( _, _ ) => reveal();
        _list.SelectionChanged += ( _, _ ) => selectionChanged();
        var content = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children = { _list }
        };
        content.Children.AddRange( actions );
        Content = content;
    }

    internal void Show( IReadOnlyList<BookBookmark> bookmarks, string? select = null )
    {
        var old = _list.ItemsSource as ViewChoice<BookBookmark>[];
        var selected = select ?? Selected?.Id;
        if ( old is not null && old.Select( row => row.Value ).SequenceEqual( bookmarks ) )
        {
            if ( select is not null )
            {
                _list.SelectedItem = old.FirstOrDefault( row => row.Value.Id == select );
            }

            return;
        }

        var rows = bookmarks
            .Select( bookmark => new ViewChoice<BookBookmark>( bookmark, UiText.Format( UiText.BookmarkListEntry, bookmark.Label, bookmark.Path ) ) )
            .ToArray();
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault( row => row.Value.Id == selected );
    }
}
