using Avalonia.LogicalTree;
using Vipl.BookProof.Review.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>Two navigation books open in Compare, the revision changed by replacing text in the named documents.</summary>
    private StudioWindow OpenNavigationComparison( params ( string Path, string Find, string Replace )[] edits )
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
        var revised = Task.Run( async () =>
        {
            var book = NavigationBook();
            foreach ( var ( path, find, replace ) in edits )
            {
                await book.ReplaceDocumentSourceAsync( path, book.GetDocumentSource( path ).Replace( find, replace ) );
            }

            return book;
        } ).GetAwaiter().GetResult();
        Pump( studio.LoadBookAsync( BookSide.Revision, revised ) );
        return studio;
    }

    /// <summary>Two navigation books whose revision changes one word in each chapter, open in Compare.</summary>
    private StudioWindow OpenTwoChangeComparison() => OpenNavigationComparison( ( "book.xhtml", "OCR error", "OCR mistake" ), ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ) );

    // #323 and #646. Keep the cross-file order from d848807a for both selection and skip navigation.
    private ( StudioWindow Studio, ListBox List ) OpenThreeChangeComparison()
    {
        var studio = OpenNavigationComparison( ( "book.xhtml", "OCR error", "OCR mistake" ), ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ),
            ( "second.xhtml", "Paragraph 30:", "Paragraph thirty:" ) );
        var list = Find<ListBox>( studio, "StudioChanges" );
        return ( studio, list );
    }

    /// <summary>The two-change comparison with its first change selected through Next.</summary>
    private ( StudioWindow Studio, ListBox List, TextChange First ) OpenFirstOfTwoChanges()
    {
        var studio = OpenTwoChangeComparison();
        var list = Find<ListBox>( studio, "StudioChanges" );
        list.SelectedIndex = - 1;
        Execute( studio, "next" );
        return ( studio, list, ( TextChange ) list.SelectedItem! );
    }

    /// <summary>
    /// Requests <paramref name="target"/>'s context menu as a right click or the menu key does, which is when a menu reads
    /// its state, and returns the menu closed again.
    /// </summary>
    private static ContextMenu RequestedMenu( Control target )
    {
        var menu = target.ContextMenu!;
        target.RaiseEvent( new ContextRequestedEventArgs() );
        Dispatcher.UIThread.RunJobs();
        menu.Close();
        Dispatcher.UIThread.RunJobs();
        return menu;
    }

    private static void SelectChange( ListBox list, TextChange change )
    {
        list.SelectedItem = list.Items.OfType<TextChange>().Single( item => item.Fingerprint == change.Fingerprint );
        Dispatcher.UIThread.RunJobs();
    }

    private static ( Dictionary<string, byte[]> Original, Dictionary<string, byte[]> Revision ) SnapshotBooks( StudioWindow studio ) =>
        ( Snapshot( studio.Session.Project.Before! ), Snapshot( studio.Session.Project.After! ) );

    /// <summary>Whether both books still have the snapshot bytes and no draft is pending.</summary>
    private static bool BooksPreserved( StudioWindow studio, Dictionary<string, byte[]> original, Dictionary<string, byte[]> revision ) =>
        Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts;

    private void SkippedChangeChecks()
    {
        // #646 and #471. Absolute navigation has a destination even after Ctrl-click clears the selection.
        Test( "First and last go to their own endpoints when no difference is selected",
            () =>
        {
            var studio = OpenTwoChangeComparison();
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 2 );
            foreach ( var ( id, target ) in new[]
            {
                ( "first-change", 0 ), ( "last-change", 1 ), ( "previous", 1 ), ( "next", 0 )
            } )
            {
                list.SelectedIndex = - 1;
                Execute( studio, id );
                Check( list.SelectedIndex == target, id );
            }
        } );

        // #646 and #324. Filtering out a skipped item must not advance twice past its successor.
        Test( "Skipping in the pending queue selects the following visible difference",
            () =>
        {
            var ( studio, list ) = OpenThreeChangeComparison();
            Execute( studio, "review-filter-pending" );
            var changes = list.Items.OfType<TextChange>().ToArray();
            Check( changes.Length == 3 );
            list.SelectedIndex = 0;
            Execute( studio, "skip-change" );
            Check( list.ItemCount == 2 && list.SelectedItem is TextChange next && next.Fingerprint == changes[ 1 ].Fingerprint );
            Check( studio.State.SkippedChanges.SequenceEqual( [ changes[ 0 ].Fingerprint ] ) );
        } );

        Test( "A right-clicked difference offers the ribbon's review commands with their state and runs them on that difference",
            () =>
        {
            var ( studio, list, first ) = OpenFirstOfTwoChanges();
            var ( original, revision ) = SnapshotBooks( studio );
            var menu = list.ContextMenu!;
            // A menu opens only on a list that is on screen: the differences are a tab of the navigator.
            var navigator = Find<TabControl>( studio, "StudioNavigator" );
            navigator.SelectedItem = navigator.Items.OfType<TabItem>().Single( tab => tab.GetLogicalDescendants().Contains( list ) );
            studio.UpdateLayout();
            Check( ReferenceEquals( RequestedMenu( list ), menu ), "The list did not open its own menu" );
            string[] offered = [ "accept", "restore", "focus-correction", "skip-change", "mark-unresolved", "batch-selected" ];
            Check( menu.Items.OfType<MenuItem>().Count() == offered.Length && offered.All( id => Item( id ).IsEnabled == studio.CommandUnavailable( id ) is null ),
                "The difference menu does not offer the review commands with their availability: " + string.Join( "; ", offered.Select( id => $"{id} {Item( id ).IsEnabled}" ) ) );
            Check( !Item( "mark-unresolved" ).IsEnabled && ToolTip.GetTip( Item( "mark-unresolved" ) ) as string == studio.CommandUnavailable( "mark-unresolved" ), "A decision that does not apply is offered or does not say why" );
            Check( Item( "skip-change" ).Header as string == UiText.RibbonSkipChange && Item( "skip-change" ).IsEnabled, "Skip is not offered on a pending difference" );

            Item( "skip-change" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ) && BooksPreserved( studio, original, revision ), "The menu did not skip the clicked difference: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
            return;
            MenuItem Item( string id ) => menu.Items.OfType<MenuItem>().Single( item => item.Tag as string == id );
        } );
        Test( "Skip change records a distinct skipped state, advances in the queue, keeps the books and survives reopening the project",
            () =>
        {
            var ( studio, list, first ) = OpenFirstOfTwoChanges();
            var ( original, revision ) = SnapshotBooks( studio );
            Execute( studio, "skip-change" );
            Check( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ) && !studio.Session.Project.Reviewed.Contains( first.Fingerprint )
                && ( ( TextChange ) list.SelectedItem! ).Fingerprint != first.Fingerprint && studio.GlobalStatus.Text == UiText.Format( UiText.ChangeSkipped, first.Number ),
                "Skipping did not record the state or advance: " + studio.GlobalStatus.Text );
            Check( BooksPreserved( studio, original, revision ), "Skipping changed a book" );

            ReopenProject( studio, "skipped.bookproof" );
            Check( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ), "The skipped state did not survive reopening the project" );

            list = Find<ListBox>( studio, "StudioChanges" );
            SelectChange( list, first );
            Execute( studio, "reviewed" );
            Check( studio.State.SkippedChanges.Count == 0 && studio.Session.Project.Reviewed.Contains( first.Fingerprint ), "Reviewing a skipped change did not replace its skipped state" );
            studio.CloseTestSession();
        } );

        Test( "Mark unresolved clears a reviewed or skipped decision, keeps the books and updates the reviewed count",
            () =>
        {
            var ( studio, list, first ) = OpenFirstOfTwoChanges();
            Check( studio.SearchCommandsFor( "mark-unresolved" ).Single( match => match.Id == "mark-unresolved" ).DisabledReason == UiText.ChangeAlreadyUnresolved, "An undecided change offered Mark unresolved" );
            Execute( studio, "reviewed" );
            var ( original, revision ) = SnapshotBooks( studio );
            Check( Find<TextBlock>( studio, "StudioReviewedCount" ).Text == UiText.Format( ReviewText.ReviewedCount, 1 ), "The review was not counted" );
            Execute( studio, "mark-unresolved" );
            Check( !studio.Session.Project.Reviewed.Contains( first.Fingerprint ) && Find<TextBlock>( studio, "StudioReviewedCount" ).Text == UiText.Format( ReviewText.ReviewedCount, 0 )
                && studio.GlobalStatus.Text == UiText.Format( UiText.ChangeMarkedUnresolved, first.Number ) && BooksPreserved( studio, original, revision ),
                "Mark unresolved did not clear the review alone: " + studio.GlobalStatus.Text );
            Execute( studio, "skip-change" );
            SelectChange( list, first );
            Execute( studio, "mark-unresolved" );
            Check( studio.State.SkippedChanges.Count == 0 && BooksPreserved( studio, original, revision ), "Mark unresolved did not clear the skipped state" );
            studio.CloseTestSession();
        } );

        Test( "Change status filter shows unresolved, confirmed, skipped and restored differences, keeps the selection and keeps decisions after reopening",
            () =>
        {
            var ( studio, list, first ) = OpenFirstOfTwoChanges();
            var second = list.Items.OfType<TextChange>().Single( change => change.Fingerprint != first.Fingerprint );
            Execute( studio, "reviewed" );
            SelectChange( list, second );
            Execute( studio, "skip-change" );
            Execute( studio, "review-filter-reviewed" );
            Check( Visible().SequenceEqual( [ first.Fingerprint ] ) && ( list.SelectedItem as TextChange )?.Fingerprint == first.Fingerprint, "Confirmed did not show the reviewed change" );
            Execute( studio, "review-filter-skipped" );
            Check( Visible().SequenceEqual( [ second.Fingerprint ] ), "Skipped did not show the skipped change" );
            Execute( studio, "review-filter-pending" );
            Check( Visible().Length == 0, "Unresolved showed a decided change" );
            Execute( studio, "review-filter-all" );
            SelectChange( list, second );
            Execute( studio, "restore" );
            Execute( studio, "review-filter-restored" );
            Check( Visible().Length == 0 && studio.State.RestoredChanges.SequenceEqual( [ second.Fingerprint ] )
                && Find<TextBlock>( studio, "StudioReviewedCount" ).Text == UiText.Format( ReviewText.RestoredChangesCount, 1 ),
                "Restored did not count the restored difference" );

            ReopenProject( studio, "statuses.bookproof" );
            Check( studio.Session.Project.Reviewed.Contains( first.Fingerprint ) && studio.State.RestoredChanges.SequenceEqual( [ second.Fingerprint ] ), "Reopening lost the decisions" );
            studio.CloseTestSession();
            return;
            string[] Visible() => [ .. list.Items.OfType<TextChange>().Select( change => change.Fingerprint ) ];
        } );
    }
}
