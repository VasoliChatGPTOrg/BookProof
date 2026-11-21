using Avalonia.Controls.Primitives;

internal sealed partial class GuiSuite
{
    private void DividerSyncChecks()
    {
        Test( "The sync control between compared panes syncs the other pane now and its hover lock switches locked and manual synchronization",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
            Execute( studio, "view-code" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code", "sync-books", "sync-manual" );
            studio.UpdateLayout();
            var control = studio.EditorHost.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-divider-sync" ) );
            Check( control.Parent is Grid columns && columns.Classes.Contains( "studio-source-columns" ) && Grid.GetColumn( control ) == 1,
                "The sync control was not placed on the divider between the compared panes" );
            var sync = control.Children.OfType<Button>().Single();
            var locked = control.Children.OfType<ToggleButton>().Single();
            Check( sync.IsEnabled && locked.IsChecked == false && !locked.IsVisible, "Manual synchronization did not show an enabled sync control with a hidden, unchecked lock" );

            var leader = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            leader.TextArea.Focus();
            leader.CaretOffset = leader.Text.IndexOf( "Paragraph 20", StringComparison.Ordinal ) + 5;
            Dispatcher.UIThread.RunJobs();
            sync.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Pump( studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position?.TextOffset == 5, "Sync now did not align the other pane: " + studio.GlobalStatus.Text );

            locked.IsChecked = true;
            Pump( studio.CommandTask );
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Locked && locked.IsVisible, "The lock did not switch to locked synchronization or hid itself" );
            locked.IsChecked = false;
            Pump( studio.CommandTask );
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Manual, "The lock did not return to manual synchronization" );
            studio.CloseTestSession();
        } );
    }
}
