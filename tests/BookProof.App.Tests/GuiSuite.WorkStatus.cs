internal sealed partial class GuiSuite
{
    private void WorkStatusChecks()
    {
        Test( "The status bar reports a running operation and its Cancel stops it without replacing the workspace, while a replaced run never clears the newer report",
            () =>
        {
            var progress = new WorkProgress();
            var canceled = 0;
            var first = progress.Begin( WorkKind.Refreshing, "first", () => canceled ++ );
            var second = progress.Begin( WorkKind.Refreshing, "second", () => canceled ++ );
            var search = progress.Begin( WorkKind.Searching, "search", () => canceled ++ );
            first.Dispose();
            Check( progress.Running.Select( activity => activity.Label ).SequenceEqual( new[] { "second", "search" } ), "A replaced run cleared or kept the wrong report" );
            progress.CancelAll();
            second.Dispose();
            search.Dispose();
            Check( canceled == 2 && progress.Running.Count == 0, "Cancel did not reach every reported run exactly once" );

            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var revision = studio.Session.Project.After;
            var opening = studio.OpenBookFromPathAsync( BookSide.Revision, Path.Combine( root, "samples", "revision.epub" ) );
            var work = Find<StackPanel>( studio, "StudioWork" );
            Check( !opening.IsCompleted && work.IsVisible && Find<TextBlock>( studio, "StudioWorkLabel" ).Text == UiText.WorkOpening, "Opening was not reported while it ran" );
            Find<Button>( studio, "StudioWorkCancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( opening );
            Dispatcher.UIThread.RunJobs();
            Check( ReferenceEquals( revision, studio.Session.Project.After ) && !work.IsVisible && studio.GlobalStatus.Text == UiText.RunningWorkCanceled,
                "Cancel did not stop the opening without replacing the book, or left its report" );
            studio.CloseTestSession();
        } );
    }
}
