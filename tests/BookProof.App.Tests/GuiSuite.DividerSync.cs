using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void DividerSyncChecks()
    {
        Test( "The sync control in the middle of the divider syncs now, shows and switches the lock and opens the synchronization options",
            () =>
        {
            var studio = OpenSecondChapterCode( "sync-manual" );
            studio.UpdateLayout();
            var control = studio.EditorHost.GetVisualDescendants().OfType<Border>().Last( border => border.Classes.Contains( "studio-divider-sync" ) );
            var columns = ( Grid ) control.Parent!;
            var middle = control.TranslatePoint( new Point( control.Bounds.Width / 2, control.Bounds.Height / 2 ), columns )!.Value;
            Check( columns.Classes.Contains( "studio-source-columns" ) && Grid.GetColumn( control ) == columns.ColumnDefinitions.Count - 2
                && Math.Abs( middle.Y - columns.Bounds.Height / 2 ) < 2 && Math.Abs( middle.X - columns.ColumnDefinitions.Take( Grid.GetColumn( control ) ).Sum( column => column.ActualWidth ) - columns.ColumnDefinitions[ Grid.GetColumn( control ) ].ActualWidth / 2 ) < 2,
                $"The sync control was not centered on the divider before the Revision pane: {middle} in {columns.Bounds}" );
            var buttons = ( ( StackPanel ) control.Child! ).Children.OfType<Button>().ToArray();
            var sync = buttons.Single( button => button.Classes.Contains( "studio-divider-sync-now" ) );
            var locked = buttons.Single( button => button.Classes.Contains( "studio-divider-sync-lock" ) );
            var options = buttons.Single( button => button.Classes.Contains( "studio-divider-sync-options" ) );
            Check( buttons.All( button => button.IsEffectivelyVisible && button.Bounds.Width > 0 ) && sync.IsEnabled && !locked.Classes.Contains( "locked" ),
                "Manual synchronization did not show the sync, lock and options buttons with the lock released" );
            // Pointer hit testing uses the rendered scene, and a disabled workspace passes the pointer through to the window: the
            // check waits for an enabled workspace and renders the laid-out divider before pointing at it.
            WaitForUi( () => buttons.All( button => button.IsEffectivelyEnabled ) );
            using ( studio.CaptureRenderedFrame() )
            {
            }

            foreach ( var button in buttons )
            {
                var center = button.TranslatePoint( new Point( button.Bounds.Width / 2, button.Bounds.Height / 2 ), studio )!.Value;
                var hit = studio.InputHitTest( center ) as Visual;
                Check( hit is not null && ( ReferenceEquals( hit, button ) || hit.GetVisualAncestors().Contains( button ) ),
                    $"The divider does not pass the pointer to its {Avalonia.Automation.AutomationProperties.GetName( button )} button at {center} in {studio.Bounds}: "
                    + string.Join( " < ",
                        ( hit is null ? [] : hit.GetVisualAncestors().Prepend( hit ) ).Take( 6 ).Select( visual => visual.GetType().FullName + string.Concat( ( visual as StyledElement )?.Classes.Select( name => "." + name ) ?? [] ) ) )
                    + " · open popups: " + string.Join( ", ",
                        studio.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.Popup>().Where( popup => popup.IsOpen ).Select( popup => ( popup.PlacementTarget ?? popup.Parent as Control )?.GetType().Name + "/" + popup.Child?.GetType().Name ) ) );
            }

            var leader = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            leader.TextArea.Focus();
            leader.CaretOffset = leader.Text.IndexOf( "Paragraph 20", StringComparison.Ordinal ) + 5;
            Dispatcher.UIThread.RunJobs();
            sync.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Pump( studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position?.TextOffset == 5, "Sync now did not align the other pane: " + studio.GlobalStatus.Text );

            locked.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Locked && locked.Classes.Contains( "locked" ), "The lock did not switch to locked synchronization" );
            locked.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Manual && !locked.Classes.Contains( "locked" ), "The lock did not return to manual synchronization" );

            var optionsCenter = options.TranslatePoint( new Point( options.Bounds.Width / 2, options.Bounds.Height / 2 ), studio )!.Value;
            studio.MouseDown( optionsCenter, MouseButton.Left );
            studio.MouseUp( optionsCenter, MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
            var menu = ( MenuFlyout ) options.Flyout!;
            var items = menu.Items.OfType<MenuItem>().ToArray();
            Check( menu.IsOpen && items.Select( item => item.Tag ).SequenceEqual( [ "sync-locked", "sync-manual", "sync-books", "sync-pdf-original", "sync-pdf-revision", "sync-all", "sync-now", "split-scroll-link", "sync-smooth", "uniform-typography-settings" ] )
                && items.Single( item => Equals( item.Tag, "sync-manual" ) ).IsChecked && items.Single( item => Equals( item.Tag, "sync-books" ) ).IsChecked,
                "The options button did not open the synchronization menu with the current mode and group checked" );
            items.Single( item => Equals( item.Tag, "sync-locked" ) ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Locked && locked.Classes.Contains( "locked" ) && items.Single( item => Equals( item.Tag, "sync-locked" ) ).IsChecked,
                "Choosing Locked in the options menu did not lock synchronization" );
            menu.Hide();
            studio.CloseTestSession();
        } );

        Test( "A synchronization cancelled by the next one leaves the shared map build running and new drafts replace it",
            () =>
        {
            var ( studio, leader ) = OpenLockedSecondChapter();
            leader.TextArea.Focus();
            leader.CaretOffset = leader.Text.IndexOf( "Paragraph 12", StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            Pump( () => studio.SynchronizationTask );
            var first = studio.NavigationMapBuild;
            Check( first is { IsCompletedSuccessfully: true }, "Locked synchronization did not build the navigation map" );

            ArrangeCodeDraft( studio, "second.xhtml", "<!-- reviewed -->" );
            Execute( studio, "sync-now" );
            var rebuilt = studio.NavigationMapBuild;
            Check( rebuilt is not null && !ReferenceEquals( rebuilt, first ), "A new draft did not replace the navigation map build" );
            Execute( studio, "sync-now" );
            Check( ReferenceEquals( studio.NavigationMapBuild, rebuilt ), "The next synchronization started another map build instead of waiting for the current one" );
            Pump( () => studio.SynchronizationTask );
            Check( rebuilt!.IsCompletedSuccessfully && ReferenceEquals( studio.NavigationMapBuild, rebuilt ) && studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position is not null,
                $"The cancelled synchronization stopped the shared map build: {rebuilt.Status} · {studio.GlobalStatus.Text}" );
            studio.CloseTestSession();
        } );

        // Issue #520 (TD-66, owner and fix): automatic synchronization reports through the synchronization control's
        // detail, so a command refused a moment earlier keeps its message while the books' navigation map is still built.
        Test( "Automatic synchronization keeps a refused command's status and reports its result in the sync control detail",
            () =>
        {
            // In freshly opened books the navigation map may still be building when the selection's automatic
            // synchronization asks for it, which is when it used to report its waiting message.
            var ( studio, leader ) = OpenLockedSecondChapter();
            string SyncDetail() => Avalonia.Automation.AutomationProperties.GetHelpText( studio.Commands[ "sync" ].First() ) ?? "";
            var locked = SyncDetail();
            Check( leader.TextArea.Focus(), "The Revision Code editor could not receive keyboard focus" );
            leader.Select( leader.Text.IndexOf( "Paragraph 20", StringComparison.Ordinal ), "Paragraph".Length );
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "clear-formatting" );
            Check( studio.GlobalStatus.Text == UiText.ContentSelectionUnchanged, "Clearing plain text was not refused: " + studio.GlobalStatus.Text );
            SettleSynchronization( studio );
            var automatic = SyncDetail();
            Check( studio.GlobalStatus.Text == UiText.ContentSelectionUnchanged && automatic != locked && !automatic.Contains( UiText.SyncPreparing, StringComparison.Ordinal ),
                $"Automatic synchronization replaced the refused command's status or left no result: {studio.GlobalStatus.Text} · detail {automatic}" );

            // Synchronizing on request reports its result in the global status and in the detail.
            Execute( studio, "sync-now" );
            Pump( () => studio.SynchronizationTask );
            Check( studio.GlobalStatus.Text != UiText.ContentSelectionUnchanged && SyncDetail().EndsWith( studio.GlobalStatus.Text!, StringComparison.Ordinal ),
                $"Sync now did not report its result in both places: {studio.GlobalStatus.Text} · detail {SyncDetail()}" );
            studio.CloseTestSession();
        } );

        Test( "Scrolling the other book with the wheel makes it lead locked synchronization",
            () =>
        {
            var ( studio, _, scroll ) = OpenLockedDesignBooks();
            var focused = studio.FocusManager.GetFocusedElement();
            WheelOver( studio, scroll );
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.ActiveSide == BookSide.Original && ReferenceEquals( studio.FocusManager?.GetFocusedElement(), focused ),
                $"The wheel did not make the Original pane lead synchronization without moving focus: active {studio.State.ActiveSide}" );
            var target = studio.Views[ BookSide.Original ].DesignBlocks.Single( entry => entry.Key == ( "second.xhtml", 15 ) ).Value;
            scroll.Offset = new( 0, target.TranslatePoint( default, ( Control ) scroll.Content! )!.Value.Y );
            SettleSynchronization( studio );
            var reading = studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Reading;
            var peer = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Reading;
            Check( reading is not null && peer is not null && peer.Location.BlockIndex == reading.Location.BlockIndex && studio.State.ReadingResources[ BookSide.Revision ] == "second.xhtml",
                $"The Revision did not follow the wheel-led Original: {reading} / {peer} · {studio.GlobalStatus.Text}" );
            studio.CloseTestSession();
        } );
    }
}
