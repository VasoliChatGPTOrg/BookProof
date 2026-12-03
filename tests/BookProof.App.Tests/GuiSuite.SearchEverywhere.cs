namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void SearchEverywhereChecks()
    {
        Test( "Search Everywhere lists actions, text, structure, files and changes of both books by category and opens the chosen place",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            Execute( studio, "mode-compare" );
            var before = Snapshot( studio.Session.Project.Before! );
            var task = studio.ExecuteAsync( "search-everywhere" );
            Dispatcher.UIThread.RunJobs();
            var palette = studio.ActiveCommandPalette!;
            Check( palette.Category == SearchCategory.All && palette.Categories is { ItemCount: 6 }, "Search Everywhere did not open on All with its categories" );

            IReadOnlyList<PlaceMatch> Search( string query, SearchCategory category )
            {
                palette.Categories!.SelectedIndex = ( int ) category;
                palette.Query.Text = query;
                Dispatcher.UIThread.RunJobs();
                Pump( () => palette.SearchTask );
                return [ .. palette.Results.Items.OfType<PlaceMatch>() ];
            }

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
            Check( studio.ActiveCommandPalette is null && studio.State.ActiveSide == BookSide.Revision && studio.State.ActivePath == "book.xhtml"
                && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.SourceOffset == ( ( DocumentLocation ) heading.Target ).SourceOffset,
                "The chosen heading was not opened" );
            Check( Preserved( studio.Session.Project.Before!, before ) && !studio.Session.HasDrafts, "Searching changed a book or left a draft" );
            studio.CloseTestSession();
        } );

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
            studio.CloseTestSession();
        } );
    }
}
