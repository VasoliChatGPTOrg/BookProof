internal sealed partial class GuiSuite
{
    private void DividerSyncChecks()
    {
        Test( "The sync control between compared panes syncs the other pane now and its hover lock switches locked and manual synchronization",
            () =>
        {
            var studio = OpenSecondChapterCode( "sync-manual" );
            studio.UpdateLayout();
            var control = studio.EditorHost.GetVisualDescendants().OfType<StackPanel>().Last( panel => panel.Classes.Contains( "studio-divider-sync" ) );
            Check( control.Parent is Grid columns && columns.Classes.Contains( "studio-source-columns" ) && Grid.GetColumn( control ) == columns.ColumnDefinitions.Count - 2
                && control.VerticalAlignment == Avalonia.Layout.VerticalAlignment.Top,
                "The sync control was not placed at the top of the divider before the Revision pane" );
            var sync = control.Children.OfType<Button>().Single( button => button.Classes.Contains( "studio-divider-sync-now" ) );
            var locked = control.Children.OfType<Button>().Single( button => button.Classes.Contains( "studio-divider-sync-lock" ) );
            Check( sync.IsEnabled && !locked.Classes.Contains( "locked" ) && !locked.IsVisible, "Manual synchronization did not show an enabled sync control with a hidden lock" );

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
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Locked && locked.Classes.Contains( "locked" ) && locked.IsVisible, "The lock did not switch to locked synchronization or hid itself" );
            locked.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.State.EffectiveSyncMode == SynchronizationMode.Manual, "The lock did not return to manual synchronization" );
            studio.CloseTestSession();
        } );
    }
}
