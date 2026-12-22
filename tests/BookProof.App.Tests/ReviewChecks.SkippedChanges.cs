using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    // #646 and #471. Absolute navigation has a destination even after Ctrl-click clears the selection.
    [ AvaloniaFact( DisplayName = "First and last go to their own endpoints when no difference is selected" ) ]
    public void FirstAndLastGoToOwnEndpoints()
    {
        var studio = OpenTwoChangeComparison();
        var list = Find<ListBox>( studio, "StudioChanges" );
        Assert.Equal( 2, list.ItemCount );
        foreach ( var ( id, target ) in new[]
        {
            ( "first-change", 0 ), ( "last-change", 1 ), ( "previous", 1 ), ( "next", 0 )
        } )
        {
            list.SelectedIndex = - 1;
            Execute( studio, id );
            Assert.True( list.SelectedIndex == target, id );
        }
    }

    // #646 and #324. Filtering out a skipped item must not advance twice past its successor.
    [ AvaloniaFact( DisplayName = "Skipping in the pending queue selects the following visible difference" ) ]
    public void SkippingInPendingQueueSelectsFollowingVisibleDifference()
    {
        var ( studio, list ) = OpenThreeChangeComparison();
        Execute( studio, "review-filter-pending" );
        var changes = list.Items.OfType<TextChange>().ToArray();
        Assert.Equal( 3, changes.Length );
        list.SelectedIndex = 0;
        Execute( studio, "skip-change" );
        Assert.True( list is { ItemCount: 2, SelectedItem: TextChange next } && next.Fingerprint == changes[ 1 ].Fingerprint );
        Assert.True( studio.State.SkippedChanges.SequenceEqual( [ changes[ 0 ].Fingerprint ] ) );
    }

    [ AvaloniaFact( DisplayName = "A right-clicked difference offers the ribbon's review commands with their state and runs them on that difference" ) ]
    public void DifferenceContextMenuOffersReviewCommands()
    {
        var ( studio, list, first ) = OpenFirstOfTwoChanges();
        var ( original, revision ) = SnapshotBooks( studio );
        var menu = list.ContextMenu!;
        // A menu opens only on a list that is on screen: the differences are a tab of the navigator.
        var navigator = Find<TabControl>( studio, "StudioNavigator" );
        navigator.SelectedItem = navigator.Items.OfType<TabItem>().Single( tab => tab.GetLogicalDescendants().Contains( list ) );
        studio.UpdateLayout();
        Assert.True( ReferenceEquals( RequestedMenu( list ), menu ), "The list did not open its own menu" );
        string[] offered = [ "accept", "restore", "focus-correction", "skip-change", "mark-unresolved", "batch-selected" ];
        Assert.True( menu.Items.OfType<MenuItem>().Count() == offered.Length && offered.All( id => Item( id ).IsEnabled == studio.CommandUnavailable( id ) is null ),
            "The difference menu does not offer the review commands with their availability: " + string.Join( "; ", offered.Select( id => $"{id} {Item( id ).IsEnabled}" ) ) );
        Assert.True( !Item( "mark-unresolved" ).IsEnabled && ToolTip.GetTip( Item( "mark-unresolved" ) ) as string == studio.CommandUnavailable( "mark-unresolved" ), "A decision that does not apply is offered or does not say why" );
        Assert.True( Item( "skip-change" ).Header as string == ReviewText.RibbonSkipChange && Item( "skip-change" ).IsEnabled, "Skip is not offered on a pending difference" );

        Item( "skip-change" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        PumpCommand( studio );
        Assert.True( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ) && BooksPreserved( studio, original, revision ), "The menu did not skip the clicked difference: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();
        return;
        MenuItem Item( string id ) => menu.Items.OfType<MenuItem>().Single( item => item.Tag as string == id );
    }

    [ AvaloniaFact( DisplayName = "Skip change records a distinct skipped state, advances in the queue, keeps the books and survives reopening the project" ) ]
    public void SkipChangeRecordsDistinctSkippedState()
    {
        var ( studio, list, first ) = OpenFirstOfTwoChanges();
        var ( original, revision ) = SnapshotBooks( studio );
        Execute( studio, "skip-change" );
        Assert.True( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ) && !studio.Session.Project.Reviewed.Contains( first.Fingerprint )
            && ( ( TextChange ) list.SelectedItem! ).Fingerprint != first.Fingerprint && studio.GlobalStatus.Text == UiText.Format( ReviewText.ChangeSkipped, first.Number ),
            "Skipping did not record the state or advance: " + studio.GlobalStatus.Text );
        Assert.True( BooksPreserved( studio, original, revision ), "Skipping changed a book" );

        ReopenProject( studio, "skipped.bookproof" );
        Assert.True( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ), "The skipped state did not survive reopening the project" );

        list = Find<ListBox>( studio, "StudioChanges" );
        SelectChange( list, first );
        Execute( studio, "reviewed" );
        Assert.True( studio.State.SkippedChanges.Count == 0 && studio.Session.Project.Reviewed.Contains( first.Fingerprint ), "Reviewing a skipped change did not replace its skipped state" );
    }

    [ AvaloniaFact( DisplayName = "Mark unresolved clears a reviewed or skipped decision, keeps the books and updates the reviewed count" ) ]
    public void MarkUnresolvedClearsReviewed()
    {
        var ( studio, list, first ) = OpenFirstOfTwoChanges();
        Assert.True( studio.SearchCommandsFor( "mark-unresolved" ).Single( match => match.Id == "mark-unresolved" ).DisabledReason == ReviewText.ChangeAlreadyUnresolved, "An undecided change offered Mark unresolved" );
        Execute( studio, "reviewed" );
        var ( original, revision ) = SnapshotBooks( studio );
        Assert.True( Find<TextBlock>( studio, "StudioReviewedCount" ).Text == UiText.Format( ReviewText.ReviewedCount, 1 ), "The review was not counted" );
        Execute( studio, "mark-unresolved" );
        Assert.True( !studio.Session.Project.Reviewed.Contains( first.Fingerprint ) && Find<TextBlock>( studio, "StudioReviewedCount" ).Text == UiText.Format( ReviewText.ReviewedCount, 0 )
            && studio.GlobalStatus.Text == UiText.Format( ReviewText.ChangeMarkedUnresolved, first.Number ) && BooksPreserved( studio, original, revision ),
            "Mark unresolved did not clear the review alone: " + studio.GlobalStatus.Text );
        Execute( studio, "skip-change" );
        SelectChange( list, first );
        Execute( studio, "mark-unresolved" );
        Assert.True( studio.State.SkippedChanges.Count == 0 && BooksPreserved( studio, original, revision ), "Mark unresolved did not clear the skipped state" );
    }

    [ AvaloniaFact( DisplayName = "Change status filter shows unresolved, confirmed, skipped and restored differences, keeps the selection and keeps decisions after reopening" ) ]
    public void ChangeStatusFilterShowsUnresolved()
    {
        var ( studio, list, first ) = OpenFirstOfTwoChanges();
        var second = list.Items.OfType<TextChange>().Single( change => change.Fingerprint != first.Fingerprint );
        Execute( studio, "reviewed" );
        SelectChange( list, second );
        Execute( studio, "skip-change" );
        Execute( studio, "review-filter-reviewed" );
        Assert.True( Visible().SequenceEqual( [ first.Fingerprint ] ) && ( list.SelectedItem as TextChange )?.Fingerprint == first.Fingerprint, "Confirmed did not show the reviewed change" );
        Execute( studio, "review-filter-skipped" );
        Assert.True( Visible().SequenceEqual( [ second.Fingerprint ] ), "Skipped did not show the skipped change" );
        Execute( studio, "review-filter-pending" );
        Assert.True( Visible().Length == 0, "Unresolved showed a decided change" );
        Execute( studio, "review-filter-all" );
        SelectChange( list, second );
        Execute( studio, "restore" );
        Execute( studio, "review-filter-restored" );
        Assert.True( Visible().Length == 0 && studio.State.RestoredChanges.SequenceEqual( [ second.Fingerprint ] )
            && Find<TextBlock>( studio, "StudioReviewedCount" ).Text == UiText.Format( ReviewText.RestoredChangesCount, 1 ),
            "Restored did not count the restored difference" );

        ReopenProject( studio, "statuses.bookproof" );
        Assert.True( studio.Session.Project.Reviewed.Contains( first.Fingerprint ) && studio.State.RestoredChanges.SequenceEqual( [ second.Fingerprint ] ), "Reopening lost the decisions" );
        studio.CloseTestSession();
        return;
        string[] Visible() => [ .. list.Items.OfType<TextChange>().Select( change => change.Fingerprint ) ];
    }
}
