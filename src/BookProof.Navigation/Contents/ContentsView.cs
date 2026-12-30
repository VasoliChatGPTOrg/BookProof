namespace Vipl.BookProof.Navigation;

/// <summary>
/// The contents under the name of their book, as the book panel and the drawer of the clean screen show them (#414): the filter, the path to the entry that is being read and
/// the list. Where the headings stand in for a missing table of contents, the view says so.
/// </summary>
public sealed class ContentsView
{
    private const string BreadcrumbSeparator = " › ";

    private readonly ReadingContents _contents;

    /// <param name="host">The window that owns the view.</param>
    /// <param name="contents">The contents that every view of the window shows.</param>
    /// <param name="close">Closes a view in front of the text.</param>
    public ContentsView( IBookNavigationHost host, ReadingContents contents, Action? close = null )
    {
        _contents = contents;
        Entries = new( host, contents, close );
        Source.Classes.Add( StudioClasses.Muted );
        Breadcrumb.TextTrimming = TextTrimming.CharacterEllipsis;
    }

    public ContentsList Entries { get; }

    public TextBlock Book { get; } = ChromeText( "", StudioClasses.PropertySection );

    public TextBlock Source { get; } = WrappedText( NavigationText.ContentsFromHeadings );

    public TextBlock Breadcrumb { get; } = ChromeText( "", StudioClasses.Muted );

    /// <summary>The parts of the view, with the actions of its place beside the name of the book.</summary>
    public Grid Build( params Control[] actions )
    {
        Grid heading = new()
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children = { Book, At( Row( actions ), 0, 1 ) }
        };
        return new()
        {
            RowDefinitions = new( "Auto,Auto,Auto,Auto,*" ),
            Children =
            {
                heading, At( Entries.Heading, 1 ), At( Source, 2 ), At( Breadcrumb, 3 ), At( Entries.Body, 4 )
            }
        };
    }

    /// <summary>Shows the contents and the entry that is being read as they are now. Showing never navigates.</summary>
    public void Show()
    {
        Book.Text = _contents.BookName is { } name ? Capitals( name ) : ControlsText.NoBookSelected;
        Source.IsVisible = _contents.FromHeadings;
        var path = _contents.CurrentPath;
        Breadcrumb.Text = string.Join( BreadcrumbSeparator, path );
        // A top-level entry is its own path; the marked row already names it.
        Breadcrumb.IsVisible = path.Length > 1;
        ToolTip.SetTip( Breadcrumb, Breadcrumb.Text );
        Entries.Show();
    }
}
