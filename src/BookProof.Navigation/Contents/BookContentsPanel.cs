using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// The book panel: the reading contents a reader navigates by, and the package resources as a separate view. The
/// contents never list stylesheets, fonts or package files, and the resources never pose as chapters.
/// </summary>
public sealed class BookContentsPanel
{
    private readonly IBookNavigationHost _host;
    private readonly ContentsView _contents;
    private readonly ToggleButton _contentsView = BookViewChoice( ControlsText.Contents );
    private readonly ToggleButton _resourcesView = BookViewChoice( NavigationText.RibbonResources );

    public BookContentsPanel( IBookNavigationHost host, ReadingContents contents )
    {
        _host = host;
        _contents = new( host, contents );
        contents.Changed += _contents.Show;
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
        _host.Named( "StudioContentsList", _contents.Entries.List );
        _host.Named( "StudioContentsBook", _contents.Book );
        _host.Named( "StudioBookContentsView", _contentsView );
        _host.Named( "StudioBookResourcesView", _resourcesView );
        _host.Named( "StudioContentsFilter", _contents.Entries.Filter );
        _host.Named( "StudioContentsBreadcrumb", _contents.Breadcrumb );
        _host.Named( "StudioContentsSource", _contents.Source );
        var contents = _contents.Build( back, forward );
        var views = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Children =
            {
                WrappingRow( _contentsView, _resourcesView ), At( contents, 1 ), At( resources, 1 )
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

    public void FocusEntry( NavigationMethod method ) => _contents.Entries.FocusEntry( method );
}
