using System.Globalization;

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
        var work = Find<DockPanel>( studio, "StudioWork" );
        Assert.True( !opening.IsCompleted && work.IsVisible && Find<TextBlock>( studio, "StudioWorkLabel" ).Text == UiText.WorkOpening, "Opening was not reported while it ran" );
        Find<Button>( studio, "StudioWorkCancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( opening );
        Dispatcher.UIThread.RunJobs();
        Assert.True( ReferenceEquals( revision, studio.Session.Project.After ) && !work.IsVisible && studio.GlobalStatus.Text == ShellText.RunningWorkCanceled,
            "Cancel did not stop the opening without replacing the book, or left its report" );
    }

    // Issue #61 (one status bar), found in a real window of 1480 DIP while a comparison ran: the report of the work took the room of the segments, which
    // were then drawn over the location of the document. The location gives way, the state of the drafts, the validation and Cancel stay readable.
    [ AvaloniaTheory( DisplayName = "The texts of the status bar keep apart while work runs, in every interface language and at every width of a desktop window" ) ]
    [ InlineData( "en" ) ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void StatusBarWithRunningWork( string language ) => WithInterfaceLanguageRestored( () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        Execute( studio, "mode-compare" );
        var bar = studio.GetVisualDescendants().OfType<Grid>().Single( grid => grid.Classes.Contains( StudioClasses.Status ) );
        var cancel = ( TextBlock ) Find<Button>( studio, "StudioWorkCancel" ).Content!;
        TextBlock[] state = [ ( TextBlock ) Find<Button>( studio, "StudioStatusDrafts" ).Content!, ( TextBlock ) studio.ValidationStatus.Content! ];
        foreach ( var width in new[]
        {
            1920, 1480, 1280, 1000, 900, 700
        } )
        {
            ResizeStudio( studio, width );
            StatusTexts.Check( studio, bar, $"{width} DIP at rest", state );
            using ( studio.Work.Begin( WorkKind.Searching, UiText.WorkSearching, () =>
            {
            } ) )
            {
                using ( studio.Work.Begin( WorkKind.Refreshing, UiText.WorkRefreshing, () =>
                {
                } ) )
                {
                    studio.UpdateLayout();
                    StatusTexts.Check( studio, bar, $"{width} DIP with running work", [ .. state, cancel ] );
                    var label = Find<TextBlock>( studio, "StudioWorkLabel" );
                    Assert.Equal( label.TranslatePoint( default, bar )!.Value.Y + label.Bounds.Height / 2,
                        cancel.TranslatePoint( default, bar )!.Value.Y + cancel.Bounds.Height / 2,
                        0.6 );
                    SaveCapture( studio, $"status-{language}-{width}.png" );
                }
            }
            studio.UpdateLayout();
        }

        Assert.True( Find<TextBlock>( studio, "StudioStatusReviewed" ).IsVisible, "The comparison shows no reviewed count" );
        studio.CloseTestSession();
    } );
}
