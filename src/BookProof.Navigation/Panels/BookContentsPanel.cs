using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.EpubNavigation;
using UiDispatcher = Avalonia.Threading.Dispatcher;

namespace Vipl.BookProof.Navigation;

/// <summary>A reading-contents row: where it leads and the draft revision its heading position was read from.</summary>
public sealed record ContentsTarget( DocumentLocation Location, string Label, int Revision )
{
    /// <summary>The entry's position in the unfiltered contents.</summary>
    public int Index { get; init; } = - 1;
}

/// <summary>Owns the contents list, filter, breadcrumbs and back and forward history for the current book.</summary>
public sealed class BookContentsPanel( IBookNavigationHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private const string BreadcrumbSeparator = " › ";

    private readonly TextBox _contentsFilter = new()
    {
        PlaceholderText = NavigationText.FilterContents
    };
    private readonly TextBlock _contentsBreadcrumb = ChromeText( "", StudioClasses.Muted );
    private readonly TextBlock _contentsSource = ChromeText( NavigationText.ContentsFromHeadings, StudioClasses.Muted );
    private readonly NavigationHistory<object> _contentsHistory = new();
    private ImmutableArray<ContentsEntry> _contentsEntries = [];
    private BookSide _contentsSide;
    private string? _contentsHistoryBook;
    // The entry the reader went to; it stands for its document until another document becomes active.
    private int _contentsChosen = - 1;

    private readonly ListBox _contentsList = new()
    {
        Classes = { StudioClasses.ContentsList }
    };
    private readonly TextBlock _contentsBook = ChromeText( "", StudioClasses.PropertySection );
    private readonly ToggleButton _contentsView = BookViewChoice( NavigationText.Contents );
    private readonly ToggleButton _resourcesView = BookViewChoice( NavigationText.RibbonResources );
    private readonly SuppressionScope _fillingContents = new();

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

    /// <summary>
    /// The book panel: the reading contents a reader navigates by, and the package resources as a separate view. The
    /// contents never list stylesheets, fonts or package files, and the resources never pose as chapters.
    /// </summary>
    public Grid Build( TreeView resources, Button back, Button forward )
    {
        host.Named( "StudioContentsList", _contentsList );
        host.Named( "StudioContentsBook", _contentsBook );
        host.Named( "StudioBookContentsView", _contentsView );
        host.Named( "StudioBookResourcesView", _resourcesView );
        host.Named( "StudioContentsFilter", _contentsFilter );
        host.Named( "StudioContentsBreadcrumb", _contentsBreadcrumb );
        host.Named( "StudioContentsSource", _contentsSource );
        AutomationProperties.SetName( _contentsList, NavigationText.Contents );
        Describe( _contentsFilter, NavigationText.FilterContents );
        _contentsBreadcrumb.TextTrimming = TextTrimming.CharacterEllipsis;
        var heading = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children =
            {
                _contentsBook,
                At( Row( back, forward ), 0, 1 )
            }
        };
        var contents = new Grid
        {
            RowDefinitions = new( "Auto,Auto,Auto,Auto,*" ),
            Children =
            {
                heading, At( _contentsFilter, 1 ), At( _contentsSource, 2 ), At( _contentsBreadcrumb, 3 ), At( _contentsList, 4 )
            }
        };
        // The text property changes at once; the list follows without waiting for a layout pass and without navigating.
        _contentsFilter.WhenTextChanges( () =>
        {
            if ( !host.IsClosed )
            {
                FillContents();
            }
        } );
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

        _contentsList.SelectionChanged += ( _, _ ) => host.Events.Start( async () =>
        {
            if ( _fillingContents.Suppressed || host.IsRendering || _contentsList.SelectedItem is not ListBoxItem { Tag: ContentsTarget target } row )
                return;

            // Navigation can rebuild the list synchronously. Let Avalonia finish notifying the original selection first.
            await UiDispatcher.Yield();
            if ( host.IsClosed || !ReferenceEquals( _contentsList.SelectedItem, row ) )
                return;
            try
            {
                // A heading without an identifier is found by its position in the revision it was read from.
                object place = target.Location.SourceOffset is null ? target.Location : new ExplorerHeading( target.Location, target.Label, target.Revision );
                // The first jump remembers where the reader was, so Back returns there.
                if ( _contentsHistory.Count == 0 && State.ActivePath is { } leaving )
                {
                    _contentsHistory.Visit( new DocumentLocation( State.ActiveSide, leaving ) );
                }
                _contentsHistory.Visit( place );
                _contentsChosen = target.Index;
                ShowContentsBreadcrumb( target.Index );
                host.HistoryChanged();
                await host.OpenAsync( place );
            }
            catch ( Exception ex )
            {
                host.Report( ex, NavigationText.Contents );
            }
        } );
        return views;

        void SelectBookView( bool showResources )
        {
            _contentsView.IsChecked = contents.IsVisible = !showResources;
            _resourcesView.IsChecked = resources.IsVisible = showResources;
        }
    }

    public void ShowBookView( bool resources ) =>
        ( resources ? _resourcesView : _contentsView ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

    /// <summary>Lists the contents of the book being read and marks the entry of the active document without navigating.</summary>
    public void Refresh()
    {
        _contentsSide = Session.BookFor( State.ActiveSide ) is not null ? State.ActiveSide : Session.Project.After is not null ? BookSide.Revision : BookSide.Original;
        var book = Session.BookFor( _contentsSide );
        _contentsBook.Text = book is null ? NavigationText.NoBookSelected : book.Name.ToUpper( CultureInfo.CurrentUICulture );
        _contentsEntries = book is null ? [] : BookContents.Read( book, ContentsDocumentSource );
        // Headings stand in for a missing table of contents, and the panel says so.
        _contentsSource.IsVisible = book is not null && !BookContents.Listed( book );
        var identity = book is null ? null : _contentsSide + "\n" + book.Name;
        if ( identity != _contentsHistoryBook )
        {
            _contentsHistoryBook = identity;
            _contentsHistory.Clear();
            _contentsChosen = - 1;
            host.HistoryChanged();
        }

        FillContents();
    }

    private string ContentsDocumentSource( string path ) => Session.FindBuffer( _contentsSide, path )?.ValidPreview ?? Session.BookFor( _contentsSide )!.GetDocumentSource( path );

    /// <summary>
    /// Shows the entries the filter keeps, each match with the ancestors that lead to it, marks an entry whose target
    /// element is missing and selects the entry of the active document. Filling never navigates.
    /// </summary>
    private void FillContents()
    {
        using ( _fillingContents.Enter() )
        {
            _contentsList.Items.Clear();
            var entries = _contentsEntries;
            var missing = entries.IsEmpty ? [] : ContentsNavigation.MissingAnchors( entries, ContentsDocumentSource );
            // The first entry of the active document stands for it; entries of other documents are never marked.
            var current = _contentsSide == State.ActiveSide ? ContentsNavigation.Current( entries, State.ActivePath, null ) : - 1;
            if ( current >= 0 && _contentsChosen >= 0 && _contentsChosen < entries.Length && entries[ _contentsChosen ].Path == State.ActivePath )
            {
                current = _contentsChosen;
            }
            ListBoxItem? active = null;
            foreach ( var index in ContentsNavigation.Filter( entries, _contentsFilter.Text ) )
            {
                var entry = entries[ index ];
                var location = new DocumentLocation( _contentsSide, entry.Path, entry.ElementId )
                {
                    SourceOffset = entry.SourceOffset
                };
                var label = missing.Contains( index ) ? ControlsText.Format( NavigationText.ContentsMissingAnchor, entry.Label ) : entry.Label;
                var row = ChromeText( label );
                row.Margin = new Thickness( entry.Depth * StudioLayout.Number( "Contents.Indent", _contentsList ), 0, 0, 0 );
                var item = new ListBoxItem
                {
                    Content = row,
                    Tag = new ContentsTarget( location, entry.Label, Session.FindBuffer( _contentsSide, entry.Path )?.Revision ?? 0 )
                    {
                        Index = index
                    }
                };
                AutomationProperties.SetName( item, ControlsText.Format( ControlsText.TwoPartDetail, label, entry.Path ) );
                ToolTip.SetTip( item, ControlsText.Format( ControlsText.TwoPartDetail, label, entry.Path ) );
                _contentsList.Items.Add( item );
                if ( index == current )
                {
                    active = item;
                }
            }
            _contentsList.SelectedItem = active;
            ShowContentsBreadcrumb( current );
        }
    }

    /// <summary>The path of contents entries that leads to the current one, outermost first.</summary>
    private void ShowContentsBreadcrumb( int index )
    {
        var path = ContentsNavigation.Breadcrumb( _contentsEntries, index );
        _contentsBreadcrumb.Text = string.Join( BreadcrumbSeparator, path.Select( entry => _contentsEntries[ entry ].Label ) );
        // A top-level entry is its own path; the marked row already names it.
        _contentsBreadcrumb.IsVisible = path.Length > 1;
        ToolTip.SetTip( _contentsBreadcrumb, _contentsBreadcrumb.Text );
    }

    /// <summary>Goes to the previous or next place of the contents history; the history itself keeps its places.</summary>
    public async Task NavigateHistoryAsync( bool back )
    {
        if ( ( back ? _contentsHistory.Back() : _contentsHistory.Forward() ) is not { } place )
            return;
        var location = place is ExplorerHeading heading ? heading.Location : ( DocumentLocation ) place;
        _contentsChosen = ContentsNavigation.Find( _contentsEntries, location.Path, location.ElementId, location.SourceOffset );
        host.HistoryChanged();
        await host.OpenAsync( place );
    }

    public string? HistoryUnavailable( bool back ) => back
        ? _contentsHistory.CanGoBack ? null : NavigationText.NoEarlierContentsPlace
        : _contentsHistory.CanGoForward ? null : NavigationText.NoLaterContentsPlace;

    public void FocusEntry()
    {
        // The marked entry takes the focus so the arrow keys continue from the document being read.
        var entry = _contentsList.SelectedItem as ListBoxItem ?? _contentsList.Items.OfType<ListBoxItem>().FirstOrDefault();
        if ( entry?.Focus( NavigationMethod.Directional ) != true )
        {
            _contentsList.Focus();
        }
    }
}
