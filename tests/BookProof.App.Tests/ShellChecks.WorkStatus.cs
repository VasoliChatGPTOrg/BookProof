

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
}
