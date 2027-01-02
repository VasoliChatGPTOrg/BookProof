namespace Vipl.BookProof.Reading;

/// <summary>
/// The bookmarks tool: the reading progress, a filter and the project's bookmarks in the order they were added. The
/// selected bookmark is kept across refreshes and across a filter that still shows it.
/// </summary>
public sealed class BookmarksPanel
{
    private readonly ListBox _list;
    private readonly TextBox _filter;
    private readonly TextBlock _progress;
    private IReadOnlyList<BookBookmark> _bookmarks = [];
    private Func<BookBookmark, string> _describe = bookmark => bookmark.Label;

    public Control Content { get; }

    public BookBookmark? Selected => ( _list.SelectedItem as ViewChoice<BookBookmark> )?.Value;

    public BookmarksPanel( INameScope names, Action reveal, Action selectionChanged, params Control[] actions )
    {
        _progress = RegisterControl( names, "StudioReadingProgress", WrappedText( "" ) );
        _filter = RegisterControl( names, "StudioBookmarkFilter", new TextBox
        {
            PlaceholderText = ReadingText.FilterBookmarks
        } );
        Describe( _filter, ReadingText.FilterBookmarks );
        _list = RegisterControl( names, "StudioBookmarks", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        } );
        Describe( _list, ReadingText.RibbonBookmarks );
        _list.DoubleTapped += ( _, _ ) => reveal();
        _list.SelectionChanged += ( _, _ ) => selectionChanged();
        // The text property changes at once; TextChanged would follow only after the next layout pass.
        _filter.WhenTextChanges( () => ShowRows( null ) );
        var content = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children = { _progress, _filter, _list }
        };
        content.Children.AddRange( actions );
        Content = content;
    }

    public void ShowProgress( string text ) => _progress.Text = text;

    /// <summary>Lists the bookmarks with the detail <paramref name="describe"/> gives each: its place, progress and state.</summary>
    public void Show( IReadOnlyList<BookBookmark> bookmarks, Func<BookBookmark, string> describe, string? select = null )
    {
        _bookmarks = [ .. bookmarks ];
        _describe = describe;
        ShowRows( select );
    }

    private void ShowRows( string? select )
    {
        var old = _list.ItemsSource as ViewChoice<BookBookmark>[];
        var selected = select ?? Selected?.Id;
        var rows = _bookmarks
            .Where( bookmark => BookBookmarks.Matches( bookmark, _filter.Text ) )
            .Select( bookmark => new ViewChoice<BookBookmark>( bookmark, _describe( bookmark ) ) )
            .ToArray();
        // A reload can reproduce every caption and ID. Commands must receive the new project's records.
        if ( old is not null && old.Length == rows.Length &&
             old.Zip( rows ).All( pair => ReferenceEquals( pair.First.Value, pair.Second.Value ) && pair.First.Caption == pair.Second.Caption ) )
        {
            if ( select is not null )
            {
                _list.SelectedItem = old.FirstOrDefault( row => row.Value.Id == select );
            }

            return;
        }

        using ListFocus keyboard = new( _list );
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault( row => row.Value.Id == selected );
    }
}
