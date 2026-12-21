namespace Vipl.BookProof.App.Tests;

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

            var studio = OpenRevision( Sample( "revision.epub" ) );
            var revision = studio.Session.Project.After;
            var opening = studio.OpenBookFromPathAsync( BookSide.Revision, Path.Combine( _repositoryRoot, "samples", "revision.epub" ) );
            var work = Find<StackPanel>( studio, "StudioWork" );
            Check( !opening.IsCompleted && work.IsVisible && Find<TextBlock>( studio, "StudioWorkLabel" ).Text == UiText.WorkOpening, "Opening was not reported while it ran" );
            Find<Button>( studio, "StudioWorkCancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( opening );
            Dispatcher.UIThread.RunJobs();
            Check( ReferenceEquals( revision, studio.Session.Project.After ) && !work.IsVisible && studio.GlobalStatus.Text == UiText.RunningWorkCanceled,
                "Cancel did not stop the opening without replacing the book, or left its report" );
        } );

        // TD-87 (#640) and the coordinator decision on #675 (comment 7921994457): the command wait stays fast and an opt-in
        // settled wait covers the delayed follow-ups of an edit or a move, preserving their failure and cancellation. The
        // idle wait must leave a pending follow-up out; the settled wait must take it and report how it ended.
        Test( "The settled wait takes a pending follow-up that the idle wait leaves out and reports its failure or cancellation",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            Settle( studio );
            TaskCompletionSource followUp = new( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.WaitWhenSettled( () => followUp.Task );

            var settled = studio.WhenSettledAsync();
            Pump( studio.WhenIdleAsync() );
            Check( !settled.IsCompleted, "The settled wait did not wait for a pending follow-up" );
            followUp.SetException( new InvalidDataException( "follow-up" ) );
            Check( EndsWith<InvalidDataException>( settled ), "The settled wait did not report a failed follow-up" );

            followUp = new( TaskCreationOptions.RunContinuationsAsynchronously );
            settled = studio.WhenSettledAsync();
            followUp.SetCanceled();
            Check( EndsWith<OperationCanceledException>( settled ), "The settled wait did not report a cancelled follow-up" );

            followUp = new( TaskCreationOptions.RunContinuationsAsynchronously );
            settled = studio.WhenSettledAsync();
            followUp.SetResult();
            Pump( settled );
            return;

            static bool EndsWith<TException>( Task wait ) where TException : Exception
            {
                try
                {
                    Pump( wait );
                    return false;
                }
                catch ( TException )
                {
                    return true;
                }
            }
        } );
    }
}
