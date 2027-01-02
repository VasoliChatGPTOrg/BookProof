using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Panels;
using Vipl.BookProof.Shell.Status;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #749. A popup may name a validation that finished while the reader was choosing an action.
    [ Fact( DisplayName = "A stale status action cannot cancel a replacement with the same caption and callback" ) ]
    public void CancelOnlyReportedRun()
    {
        WorkProgress progress = new();
        var count = 0;
        Action cancel = () => count ++;
        using var previous = progress.Begin( WorkKind.Validating, "Check", cancel );
        var stale = Assert.Single( progress.Running );
        using var current = progress.Begin( WorkKind.Validating, "Check", cancel );
        Assert.False( progress.Cancel( stale ) );
        Assert.True( progress.IsRunning( WorkKind.Validating ) );
        Assert.True( progress.Cancel( Assert.Single( progress.Running ) ) );
        Assert.Equal( 1, count );
    }

    public enum PendingWork
    {
        Command, Navigation, Event, Background, Operation
    }

    // TD-87 (#640: "one idle wait") and #581. Each kind of work keeps the workspace busy by itself. The wait only waits: whoever
    // started the work observes its failure.
    [ AvaloniaTheory( DisplayName = "The idle wait covers a command, navigation, event handler, background work and reported operation" ) ]
    [ InlineData( PendingWork.Command ) ]
    [ InlineData( PendingWork.Navigation ) ]
    [ InlineData( PendingWork.Event ) ]
    [ InlineData( PendingWork.Background ) ]
    [ InlineData( PendingWork.Operation ) ]
    public async Task IdleWaitCoversPendingWork( PendingWork kind )
    {
        TaskCompletionSource work = new( TaskCreationOptions.RunContinuationsAsynchronously );
        List<Exception> failures = [];
        EventWork events = new( failures.Add );
        WorkProgress reported = new();
        var command = Task.CompletedTask;
        WorkspaceActivity activity = new( reported, events, () => command );
        Assert.True( activity.WhenIdleAsync().IsCompletedSuccessfully );
        Assert.Empty( activity.Pending );
        switch ( kind )
        {
            case PendingWork.Command:
                command = work.Task;
                break;
            case PendingWork.Navigation:
                Assert.Same( work.Task, activity.Track( work.Task ) );
                break;
            case PendingWork.Event:
                events.Start( () => work.Task );
                break;
            case PendingWork.Background:
                activity.WaitWhenIdle( () => work.Task );
                break;
            case PendingWork.Operation:
                _ = ReportAsync();
                break;
            default:
                throw new ArgumentOutOfRangeException( nameof( kind ), kind, null );
        }

        var idle = activity.WhenIdleAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.False( idle.IsCompleted );
        // #575, run 2718: the report of a packaged application that stops names the work that did not end.
        var pending = Assert.Single( activity.Pending );
        Assert.Equal( kind switch
        {
            PendingWork.Command => "command",
            PendingWork.Navigation => "started command or navigation",
            PendingWork.Event => "event handler",
            PendingWork.Background => "() => work.Task",
            _ => "search"
        }, pending );
        work.SetException( new InvalidDataException( "work" ) );
        await idle;
        Assert.Empty( activity.Pending );
        Assert.Equal( kind == PendingWork.Event ? 1 : 0, failures.Count );
        return;

        async Task ReportAsync()
        {
            using ( reported.Begin( WorkKind.Searching, "search", () => Assert.Fail( "A wait cancels nothing." ) ) )
            {
                await work.Task;
            }
        }
    }

    // TD-87 (#640) and the coordinator decision on #675 (comment 7921994457): the command wait stays fast and an opt-in
    // settled wait covers the delayed follow-ups of an edit or a move, preserving their failure and cancellation. The
    // idle wait must leave a pending follow-up out; the settled wait must take it and report how it ended. #581 moved the
    // waits, and this check from the GUI suite with them.
    [ AvaloniaFact( DisplayName = "The settled wait takes a pending follow-up that the idle wait leaves out and reports its failure or cancellation" ) ]
    public async Task SettledWaitReportsFollowUps()
    {
        await Assert.ThrowsAsync<InvalidDataException>( () => SettleAsync( followUp => followUp.SetException( new InvalidDataException( "follow-up" ) ) ) );
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => SettleAsync( followUp => followUp.SetCanceled( TestContext.Current.CancellationToken ) ) );
        await SettleAsync( followUp => followUp.SetResult() );

        // A follow-up can queue the next one, which the same wait takes too.
        TaskCompletionSource first = new( TaskCreationOptions.RunContinuationsAsynchronously );
        TaskCompletionSource next = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var settled = Activity( () => first.Task.IsCompleted ? next.Task : first.Task ).WhenSettledAsync();
        first.SetResult();
        Dispatcher.UIThread.RunJobs();
        Assert.False( settled.IsCompleted );
        next.SetResult();
        await settled;
        return;

        static WorkspaceActivity Activity( Func<Task> followUp )
        {
            WorkspaceActivity activity = new( new(), new( failure => Assert.Fail( failure.Message ) ), () => Task.CompletedTask );
            activity.WaitWhenSettled( followUp );
            return activity;
        }

        static async Task SettleAsync( Action<TaskCompletionSource> finish )
        {
            TaskCompletionSource followUp = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var activity = Activity( () => followUp.Task );
            var settled = activity.WhenSettledAsync();
            await activity.WhenIdleAsync();
            Assert.False( settled.IsCompleted );
            finish( followUp );
            await settled;
        }
    }

    // #651 (the status bar's operation report and its Cancel) and #581. The newest operation is named with the number of the
    // others, and one Cancel stops them all.
    [ AvaloniaFact( DisplayName = "The status bar names the running operations and cancels them together" ) ]
    public void ReportsRunningWork()
    {
        WorkProgress progress = new();
        NameScope names = new();
        StatusPanel status = new( names, new( [], _ => "" ), "", new TextBlock(), new TextBlock(), progress );
        var report = names.Find<DockPanel>( "StudioWork" )!;
        var label = names.Find<TextBlock>( "StudioWorkLabel" )!;
        Assert.False( report.IsVisible );
        var canceled = 0;
        using var opening = progress.Begin( WorkKind.Opening, "Opening", () => canceled ++ );
        Assert.True( report.IsVisible );
        Assert.Equal( "Opening", label.Text );
        using var search = progress.Begin( WorkKind.Searching, "Search", () => canceled ++ );
        Assert.Equal( ControlsText.Format( ShellText.WorkWithOthers, "Search", 1 ), label.Text );
        names.Find<Button>( "StudioWorkCancel" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.Equal( 2, canceled );
        Assert.False( report.IsVisible );
        Assert.Equal( ShellText.RunningWorkCanceled, status.GlobalStatus.Text );
    }
}
