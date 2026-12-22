using Avalonia.Controls.Primitives;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void SearchEverywhereChecks()
    {
        SearchContributions();
        // #223 (84bf36b9) and #647: the complete edition retains all six groups, navigation and original bytes.
        Test( "Search Everywhere lists actions, text, structure, files and changes of both books by category and opens the chosen place",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            Execute( studio, "mode-compare" );
            var before = Snapshot( studio.Session.Project.Before! );
            var task = studio.ExecuteAsync( "search-everywhere" );
            Dispatcher.UIThread.RunJobs();
            var palette = studio.ActiveCommandPalette!;
            Check( palette is { Category: SearchCategory.All, Categories.ItemCount: 6 }, "Search Everywhere did not open on All with its categories" );

            var text = Search( "judgement", SearchCategory.Text );
            Check( text.Count > 0 && text.All( place => place.Category == SearchCategory.Text ) && !palette.Results.Items.OfType<CommandMatch>().Any()
                && text.Select( place => ( ( SourceSearchMatch ) place.Target ).Document.Side ).Distinct().Count() == 2,
                "Text results did not cover both books" );
            Check( Search( "editorial", SearchCategory.Structure ).Select( place => place.Target ).OfType<DocumentLocation>().Select( location => location.Side ).Distinct().Count() == 2,
                "The headings of both books were not found" );
            Check( Search( "nav", SearchCategory.Files ).Any( place => place.Target is DocumentLocation { Side: BookSide.Revision, Path: "nav.xhtml" } ), "Book resources were not found" );
            Check( Search( "1792", SearchCategory.Changes ).Any( place => place.Target is TextChange change && change.AfterText.Contains( "1792", StringComparison.Ordinal ) ),
                "Comparison changes were not found" );
            Check( Search( "export", SearchCategory.Actions ).Count == 0 && palette.Results.Items.OfType<CommandMatch>().Any( command => command.Id == "export" ),
                "Actions listed places or lost commands" );
            var all = Search( "editorial", SearchCategory.All );
            Check( all.Select( place => place.Category ).Distinct().Count() >= 2 && all.GroupBy( place => place.Category ).All( group => group.Count() <= SearchEverywhere.GroupPreviewLimit ),
                "All did not preview several groups" );

            var heading = Search( "editorial", SearchCategory.Structure ).First( place => place.Target is DocumentLocation { Side: BookSide.Revision } );
            palette.Results.SelectedItem = heading;
            palette.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
            Pump( task );
            Check( studio.ActiveCommandPalette is null && studio.State is { ActiveSide: BookSide.Revision, ActivePath: "book.xhtml" }
                                                       && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.SourceOffset == ( ( DocumentLocation ) heading.Target ).SourceOffset,
                "The chosen heading was not opened" );
            Check( Preserved( studio.Session.Project.Before!, before ) && !studio.Session.HasDrafts, "Searching changed a book or left a draft" );
            return;

            IReadOnlyList<PlaceMatch> Search( string query, SearchCategory category )
            {
                palette.Categories!.SelectedIndex = ( int ) category;
                palette.Query.Text = query;
                Dispatcher.UIThread.RunJobs();
                Pump( () => palette.SearchTask );
                return [ .. palette.Results.Items.OfType<PlaceMatch>() ];
            }
        } );

        // #223 (84bf36b9): distinguish two isolated Shift presses from holding Shift for another key.
        Test( "Double Shift opens Search Everywhere while Shift held for another key does not",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            for ( var press = 0; press < 2; press ++ )
            {
                studio.KeyPress( Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null );
                KeyStroke( studio, Key.Left, RawInputModifiers.Shift, PhysicalKey.ArrowLeft, null );
                studio.KeyRelease( Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null );
                Dispatcher.UIThread.RunJobs();
            }

            Check( studio.ActiveCommandPalette is null, "Shift held for another key opened Search Everywhere" );
            KeyStroke( studio, Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null );
            KeyStroke( studio, Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null );
            var palette = studio.ActiveCommandPalette;
            Check( palette is { Category: SearchCategory.All }, "Double Shift did not open Search Everywhere on All" );
            palette!.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape
            } );
            Dispatcher.UIThread.RunJobs();
            Check( studio.ActiveCommandPalette is null, "Escape did not close Search Everywhere" );
        } );
    }

    private static ( Task Search, SearchPalette Palette ) FindPlacesInPalette( StudioWindow studio, SearchCategory category, string query )
    {
        var search = studio.ExecuteAsync( "search-everywhere" );
        Dispatcher.UIThread.RunJobs();
        var palette = studio.ActiveCommandPalette!;
        palette.Categories!.SelectedIndex = ( int ) category;
        palette.Query.Text = query;
        Pump( () => palette.SearchTask );
        return ( search, palette );
    }

    private void SearchContributions()
    {
        // #647 and #223 (0a615f82, 84bf36b9). A place can remain visible after a peer changes the draft.
        // A matching resource path alone cannot authorize the old heading offset.
        Test( "Search Everywhere refuses a heading removed from the draft while the palette is open",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            try
            {
                var book = studio.Session.Project.After!;
                var before = Snapshot( book );
                var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
                var ( search, palette ) = FindPlacesInPalette( studio, SearchCategory.Structure, "editorial" );
                var place = palette.Results.Items.OfType<PlaceMatch>().First( item => item.Target is DocumentLocation { Path: "book.xhtml" } );
                const string draft = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>New</title></head><body><p>New text</p></body></html>";
                studio.Session.UpdateDraft( buffer, draft );
                var position = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
                palette.Close( place );
                Pump( search );
                Check( studio.GlobalStatus.Text == NavigationText.SearchEverywherePlaceUnavailable, "An obsolete heading was opened by path alone" );
                Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position == position );
                Check( buffer.Draft == draft && Preserved( book, before ) && !studio.Session.CanUndo );
            }
            finally
            {
                studio.CloseTestSession();
            }
        } );

        // #647 and #223 (84bf36b9, 1d6ced3b). A matching fingerprint cannot authorize navigation after the comparison changed.
        Test( "Search Everywhere refuses a comparison result when its options change before opening",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            Execute( studio, "mode-compare" );
            var changes = Find<ListBox>( studio, "StudioChanges" );
            changes.SelectedItem = null;
            var original = Snapshot( studio.Session.Project.Before! );
            var ( search, palette ) = FindPlacesInPalette( studio, SearchCategory.Changes, "1792" );
            var match = palette.Results.Items.OfType<PlaceMatch>().First( item => item.Target is TextChange );
            var options = studio.Session.Project.Options;
            Check( studio.Session.ChangeComparisonOptions( options with
            {
                IgnoreWhitespace = !options.IgnoreWhitespace
            } ) );
            var selection = changes.SelectedItem;
            palette.Close( match );
            Pump( search );
            Check( studio.GlobalStatus.Text == NavigationText.SearchEverywherePlaceUnavailable, "An obsolete comparison opened a search result" );
            Check( ReferenceEquals( selection, changes.SelectedItem ) && !studio.Session.HasDrafts );
            Check( Preserved( studio.Session.Project.Before!, original ) );
        } );

        // #647/#223: edition order cannot change All. A provider completing after cancellation cannot
        // publish an old query or start work in the next provider. Omitted categories leave no dead tab.
        Test( "Search Everywhere uses installed providers in category order and drops superseded work",
            () =>
        {
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var fileQueries = new List<string>();
            var studio = OpenComposedStudio( services =>
            {
                foreach ( var registration in services.Where( item => item.ServiceType == typeof( PlaceSearchProvider ) ).ToArray() )
                {
                    services.Remove( registration );
                }
                services.AddSingleton( new PlaceSearchProvider( SearchCategory.Files, ( _, request, _, _ ) =>
                {
                    fileQueries.Add( request.Query );
                    return Task.FromResult<IReadOnlyList<PlaceMatch>>( [] );
                } ) );
                services.AddSingleton( new PlaceSearchProvider( SearchCategory.Structure,
                    async ( _, request, _, _ ) =>
                {
                    IReadOnlyList<PlaceMatch> found = [ new( SearchCategory.Structure, request.Query, "chapter", new DocumentLocation( BookSide.Revision, "book.xhtml" ) ) ];
                    if ( request.Query != "previous" )
                        return found;

                    entered.SetResult();
                    await release.Task;
                    return found;
                } ) );
            } );

            var search = studio.ExecuteAsync( "search-everywhere" );
            Dispatcher.UIThread.RunJobs();
            var palette = studio.ActiveCommandPalette!;
            var tabs = palette.Categories!.Items.OfType<TabStripItem>().Select( item => ( SearchCategory ) item.Tag! );
            Check( tabs.SequenceEqual( [ SearchCategory.All, SearchCategory.Actions, SearchCategory.Structure, SearchCategory.Files ] ) );
            palette.Query.Text = "previous";
            Pump( entered.Task );
            var previous = palette.SearchTask;
            palette.Query.Text = "current";
            Dispatcher.UIThread.RunJobs();
            release.SetResult();
            Pump( previous );
            Pump( () => palette.SearchTask );
            Check( fileQueries.SequenceEqual( [ "current" ] ) );
            Check( palette.Results.Items.OfType<PlaceMatch>().Single().Title == "current" );
            SaveCapture( ( Window ) TopLevel.GetTopLevel( palette )!, "search-provider-subset.png" );
            palette.Close();
            Pump( search );
        } );

        // #647: a category has one owner. All and Actions always belong to the shell.
        Test( "Search Everywhere refuses duplicate or reserved categories",
            () =>
        {
            PlaceSearchProvider files = new( SearchCategory.Files, ( _, _, _, _ ) => throw new InvalidOperationException() );
            Check( !DocumentPlaceSearch.Compose( [] ).HasPlaces );
            foreach ( var category in new[] { SearchCategory.Files, SearchCategory.All, SearchCategory.Actions } )
            {
                try
                {
                    _ = DocumentPlaceSearch.Compose( [ files, files with
                    {
                        Category = category
                    } ] );
                    Check( false );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == UiText.Format( UiText.InvalidSearchRegistration, category ) );
                }
            }
        } );
    }
}
