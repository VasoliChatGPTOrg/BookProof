

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    [ AvaloniaFact( DisplayName = "The status bar reports a running operation and its Cancel stops it without replacing the workspace, while a replaced run never clears the newer report" ) ]
    public void StatusBarCancelsRunningOperation()
    {
        var progress = new WorkProgress();
        var canceled = 0;
        var first = progress.Begin( WorkKind.Refreshing, "first", () => canceled ++ );
        var second = progress.Begin( WorkKind.Refreshing, "second", () => canceled ++ );
        var search = progress.Begin( WorkKind.Searching, "search", () => canceled ++ );
        first.Dispose();
        Assert.True( progress.Running.Select( activity => activity.Label ).SequenceEqual( new[] { "second", "search" } ), "A replaced run cleared or kept the wrong report" );
        progress.CancelAll();
        second.Dispose();
        search.Dispose();
        Assert.True( canceled == 2 && progress.Running.Count == 0, "Cancel did not reach every reported run exactly once" );

        var studio = OpenRevision( Sample( "revision.epub" ) );
        var revision = studio.Session.Project.After;
        var opening = studio.OpenBookFromPathAsync( BookSide.Revision, Path.Combine( RepositoryRoot, "samples", "revision.epub" ) );
        var work = Find<StackPanel>( studio, "StudioWork" );
        Assert.True( !opening.IsCompleted && work.IsVisible && Find<TextBlock>( studio, "StudioWorkLabel" ).Text == UiText.WorkOpening, "Opening was not reported while it ran" );
        Find<Button>( studio, "StudioWorkCancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( opening );
        Dispatcher.UIThread.RunJobs();
        Assert.True( ReferenceEquals( revision, studio.Session.Project.After ) && !work.IsVisible && studio.GlobalStatus.Text == ShellText.RunningWorkCanceled,
            "Cancel did not stop the opening without replacing the book, or left its report" );
    }

    // #63 with the Cancel of running work from #61 (a22efc5b2). An opened book belongs to the session before its comparison and
    // validation run. Cancel ends that wait: the page, the change list and the inputs then belong to the opened book and not to the
    // one before it, and the next refresh brings the results.
    [ AvaloniaFact( DisplayName = "Canceling the comparison of an opened book shows the book without results until the next refresh" ) ]
    public void CancelShowsOpenedBook()
    {
        using var gate = new ValidationGate();
        var studio = Track( new StudioWindow( ScriptedRuntime( gate.Analysis ), "compare" ) );
        studio.Show();
        var ( original, revision ) = ReviewBooks();
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        Assert.Equal( ControlsText.Format( ReviewText.VisibleChangeCount, 0, 0, "" ), Changes() );

        gate.Blocked = true;
        var opening = studio.LoadBookAsync( BookSide.Revision, revision );
        WaitForUi( () => gate.Entered.IsSet );
        Find<Button>( studio, "StudioWorkCancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        gate.Release.Set();
        Pump( opening );
        Dispatcher.UIThread.RunJobs();
        Assert.Same( revision, studio.Session.Project.After );
        Assert.Contains( "OCR mistake", string.Concat( RevisionDesignRuns( studio ).Select( run => run.Text ) ), StringComparison.Ordinal );
        Assert.Equal( ControlsText.Format( ReviewText.VisibleChangeCount, 0, 0, ReviewText.ComparisonStaleSuffix ), Changes() );
        Assert.Equal( UiText.RefreshCanceled, studio.GlobalStatus.Text );
        Assert.False( Find<StackPanel>( studio, "StudioWork" ).IsVisible );
        Assert.Null( studio.CommandUnavailable( "open-revision" ) );

        gate.Blocked = false;
        Pump( studio.RefreshLiveAsync() );
        Assert.Equal( ControlsText.Format( ReviewText.VisibleChangeCount, 2, 2, "" ), Changes() );
        return;

        string? Changes() => Find<TextBlock>( studio, "StudioChangeCount" ).Text;
    }
}
