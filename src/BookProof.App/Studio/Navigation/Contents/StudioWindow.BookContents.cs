using Avalonia.Automation;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace BookProof.App;

/// <summary>A reading-contents row: where it leads and the draft revision its heading position was read from.</summary>
internal sealed record ContentsTarget( DocumentLocation Location, string Label, int Revision );

public sealed partial class StudioWindow
{
    private const string ShowContentsCommand = "book-contents";

    private readonly ListBox _contentsList = new()
    {
        Classes = { "studio-contents-list" }
    };
    private readonly TextBlock _contentsBook = ChromeText( "", "property-section" );
    private readonly ToggleButton _contentsView = BookViewChoice( UiText.Contents );
    private readonly ToggleButton _resourcesView = BookViewChoice( UiText.RibbonResources );
    private bool _fillingContents;

    private static ToggleButton BookViewChoice( string title )
    {
        var choice = new ToggleButton
        {
            Content = Text( title ),
            Classes = { "studio-command-surface", "studio-command", "studio-book-view" }
        };
        Describe( choice, title );
        return choice;
    }

    /// <summary>
    /// The book panel: the reading contents a reader navigates by, and the package resources as a separate view. The
    /// contents never list stylesheets, fonts or package files, and the resources never pose as chapters.
    /// </summary>
    private Grid BookNavigation( TreeView resources )
    {
        Named( "StudioContentsList", _contentsList );
        Named( "StudioBookContentsView", _contentsView );
        Named( "StudioBookResourcesView", _resourcesView );
        AutomationProperties.SetName( _contentsList, UiText.Contents );
        var contents = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Children = { _contentsBook, At( _contentsList, 1 ) }
        };
        var views = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Children =
            {
                Row( _contentsView, _resourcesView ), At( contents, 1 ), At( resources, 1 )
            }
        };
        views.Children[ 0 ].Classes.Add( "studio-book-views" );

        void Show( bool showResources )
        {
            _contentsView.IsChecked = contents.IsVisible = !showResources;
            _resourcesView.IsChecked = resources.IsVisible = showResources;
        }
        _contentsView.Click += ( _, _ ) => Show( false );
        _resourcesView.Click += ( _, _ ) => Show( true );
        Show( false );

        _contentsList.SelectionChanged += async ( _, _ ) =>
        {
            if ( _fillingContents || _rendering || _contentsList.SelectedItem is not ListBoxItem { Tag: ContentsTarget target } )
                return;
            try
            {
                // A heading without an identifier is found by its position in the revision it was read from.
                await OpenExplorerLocationAsync( target.Location.SourceOffset is null ? target.Location : new ExplorerHeading( target.Location, target.Label, target.Revision ) );
            }
            catch ( Exception ex )
            {
                ShowOperationFailure( ex, UiText.Contents, UiText.CouldNotOpenResourceMessage );
            }
        };
        return views;
    }

    private void ShowBookView( bool resources ) =>
        ( resources ? _resourcesView : _contentsView ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

    /// <summary>Lists the contents of the book being read and marks the entry of the active document without navigating.</summary>
    private void RefreshBookContents()
    {
        var side = Session.BookFor( State.ActiveSide ) is not null ? State.ActiveSide : Session.Project.After is not null ? BookSide.Revision : BookSide.Original;
        var book = Session.BookFor( side );
        _fillingContents = true;
        try
        {
            _contentsList.Items.Clear();
            _contentsBook.Text = book is null ? UiText.NoBookSelected : book.Name.ToUpper( System.Globalization.CultureInfo.CurrentUICulture );
            if ( book is null )
                return;

            var entries = BookContents.Read( book, path => Session.FindBuffer( side, path )?.ValidPreview ?? book.GetDocumentSource( path ) );
            ListBoxItem? active = null;
            foreach ( var entry in entries )
            {
                var location = new DocumentLocation( side, entry.Path, entry.ElementId )
                {
                    SourceOffset = entry.SourceOffset
                };
                var row = ChromeText( entry.Label );
                row.Margin = new Thickness( entry.Depth * StudioLayout.Number( "Contents.Indent", this ), 0, 0, 0 );
                var item = new ListBoxItem
                {
                    Content = row,
                    Tag = new ContentsTarget( location, entry.Label, Session.FindBuffer( side, entry.Path )?.Revision ?? 0 )
                };
                AutomationProperties.SetName( item, UiText.Format( UiText.TwoPartDetail, entry.Label, entry.Path ) );
                ToolTip.SetTip( item, UiText.Format( UiText.TwoPartDetail, entry.Label, entry.Path ) );
                _contentsList.Items.Add( item );
                // The first entry of the active document stands for it; entries of other documents are never marked.
                if ( active is null && side == State.ActiveSide && entry.Path == State.ActivePath )
                {
                    active = item;
                }
            }
            _contentsList.SelectedItem = active;
        }
        finally
        {
            _fillingContents = false;
        }
    }

    private void RegisterBookContents() => _commandRouter.Register( ShowContentsCommand,
        async () =>
    {
        await FocusToolAsync( BookProof.Core.WorkspaceDockingState.BookPane );
        ShowBookView( false );
        // The marked entry takes the focus so the arrow keys continue from the document being read.
        UpdateLayout();
        var entry = _contentsList.SelectedItem as ListBoxItem ?? _contentsList.Items.OfType<ListBoxItem>().FirstOrDefault();
        if ( entry?.Focus( NavigationMethod.Directional ) != true )
        {
            _contentsList.Focus();
        }
    } );
}
