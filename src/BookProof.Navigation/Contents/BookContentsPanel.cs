using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// The book panel: the reading contents a reader navigates by, and the package resources as a separate view. The
/// contents never list stylesheets, fonts or package files, and the resources never pose as chapters.
/// </summary>
public sealed class BookContentsPanel
{
    private const string BreadcrumbSeparator = " › ";

    private readonly IBookNavigationHost _host;
    private readonly ReadingContents _contents;
    private readonly ContentsList _list;
    private readonly TextBlock _breadcrumb = ChromeText( "", StudioClasses.Muted );
    private readonly TextBlock _source = ChromeText( NavigationText.ContentsFromHeadings, StudioClasses.Muted );
    private readonly TextBlock _book = ChromeText( "", StudioClasses.PropertySection );
    private readonly ToggleButton _contentsView = BookViewChoice( ControlsText.Contents );
    private readonly ToggleButton _resourcesView = BookViewChoice( NavigationText.RibbonResources );

    public BookContentsPanel( IBookNavigationHost host, ReadingContents contents )
    {
        ( _host, _contents ) = ( host, contents );
        _list = new( host, contents );
        contents.Changed += Show;
    }

    private static ToggleButton BookViewChoice( string title )
    {
        var choice = new ToggleButton
        {
            Content = Text( title ),
            Classes = { StudioClasses.CommandSurface, StudioClasses.Command, StudioClasses.BookView }
        };
        Describe( choice, title );
        return choice;
    }

    public Grid Build( TreeView resources, Button back, Button forward )
    {
        _host.Named( "StudioContentsList", _list.List );
        _host.Named( "StudioContentsBook", _book );
        _host.Named( "StudioBookContentsView", _contentsView );
        _host.Named( "StudioBookResourcesView", _resourcesView );
        _host.Named( "StudioContentsFilter", _list.Filter );
        _host.Named( "StudioContentsBreadcrumb", _breadcrumb );
        _host.Named( "StudioContentsSource", _source );
        _breadcrumb.TextTrimming = TextTrimming.CharacterEllipsis;
        var heading = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children =
            {
                _book,
                At( Row( back, forward ), 0, 1 )
            }
        };
        var contents = new Grid
        {
            RowDefinitions = new( "Auto,Auto,Auto,Auto,*" ),
            Children =
            {
                heading, At( _list.Heading, 1 ), At( _source, 2 ), At( _breadcrumb, 3 ), At( _list.Body, 4 )
            }
        };
        var views = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Children =
            {
                Row( _contentsView, _resourcesView ), At( contents, 1 ), At( resources, 1 )
            }
        };
        views.Children[ 0 ].Classes.Add( StudioClasses.BookViews );

        _contentsView.Click += ( _, _ ) => SelectBookView( false );
        _resourcesView.Click += ( _, _ ) => SelectBookView( true );
        SelectBookView( false );
        return views;

        void SelectBookView( bool showResources )
        {
            _contentsView.IsChecked = contents.IsVisible = !showResources;
            _resourcesView.IsChecked = resources.IsVisible = showResources;
        }
    }

    public void ShowBookView( bool resources ) =>
        ( resources ? _resourcesView : _contentsView ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

    public void FocusEntry() => _list.FocusEntry();

    private void Show()
    {
        _book.Text = _contents.BookName is { } name ? Capitals( name ) : ControlsText.NoBookSelected;
        // Headings stand in for a missing table of contents, and the panel says so.
        _source.IsVisible = _contents.FromHeadings;
        var path = _contents.CurrentPath;
        _breadcrumb.Text = string.Join( BreadcrumbSeparator, path );
        // A top-level entry is its own path; the marked row already names it.
        _breadcrumb.IsVisible = path.Length > 1;
        ToolTip.SetTip( _breadcrumb, _breadcrumb.Text );
        _list.Show();
    }
}
