using System.Globalization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #749. Both the ribbon and the status bar must cancel only the revision check after switching to the original.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Revision validation can be stopped independently or report completion without taking focus from the original" ) ]
    [ InlineData( true, false ) ]
    [ InlineData( true, true ) ]
    [ InlineData( false, false ) ]
    public void RevisionCheckFromOriginal( bool stop, bool fromRibbon )
    {
        using var gate = new ValidationGate();
        var studio = OpenFindingsNavigationStudio( gate.Analysis, "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Revision</title></head><body><p>Revision</p></body></html>" );
        Execute( studio, "workspace-compare" );
        Select( BookSide.Original );
        Execute( studio, "view-code" );
        Select( BookSide.Revision );
        Execute( studio, "validation" );
        gate.WhilePaused( gate.StartOutdatedValidation( studio ),
            () =>
        {
            Select( BookSide.Original );
            var owner = studio.Session.Project.After!.Name;
            Assert.Contains( owner, Find<TextBlock>( studio, "StudioWorkLabel" ).Text!, StringComparison.Ordinal );
            if ( !stop )
            {
                studio.Views[ BookSide.Original ].Editors[ "original.html" ].TextArea.Focus();
                return;
            }
            var otherCanceled = false;
            using var search = studio.Work.Begin( WorkKind.Searching, UiText.WorkSearching, () => otherCanceled = true );
            if ( fromRibbon )
            {
                var action = studio.Commands[ "validation-cancel" ].OfType<Button>().First();
                Assert.True( action.IsEnabled );
                action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                WaitForUi( () => !studio.Work.IsRunning( WorkKind.Validating ) );
            }
            else
            {
                var cancel = Find<Button>( studio, "StudioWorkCancel" );
                cancel.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                var menu = cancel.ContextMenu!;
                var validation = menu.Items.OfType<MenuItem>().Single( item => item.Header is string title && title.Contains( owner, StringComparison.Ordinal ) );
                validation.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
                menu.Close();
            }
            Assert.False( studio.Work.IsRunning( WorkKind.Validating ) );
            Assert.True( studio.Work.IsRunning( WorkKind.Searching ) );
            Assert.False( otherCanceled );
            var counter = Find<TextBlock>( studio, "StudioValidationCounter" );
            Assert.Equal( FindingsText.ValidationStale, counter.Text );
            Assert.Contains( "studio-validation-stale", counter.Classes );
            Assert.Contains( owner, studio.GlobalStatus.Text!, StringComparison.Ordinal );
            Assert.Contains( UiText.ValidationCanceled, studio.GlobalStatus.Text!, StringComparison.Ordinal );
        } );
        Assert.Equal( BookSide.Original, studio.State.ActiveSide );
        if ( stop )
        {
            SaveCapture( studio, fromRibbon ? "win19-749-ribbon-canceled.png" : "win19-749-validation-canceled.png" );
        }
        else
        {
            Assert.True( studio.Views[ BookSide.Original ].Editors[ "original.html" ].IsKeyboardFocusWithin );
            Assert.Contains( studio.Session.Project.After!.Name, studio.GlobalStatus.Text!, StringComparison.Ordinal );
            Assert.Contains( ShellText.ValidationPanel, studio.GlobalStatus.Text!, StringComparison.Ordinal );
            SaveCapture( studio, "win19-749-validation-complete.png" );
        }
        return;

        void Select( BookSide side )
        {
            studio.BookTabs.SelectedItem = studio.BookTabs.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, side ) );
            Dispatcher.UIThread.RunJobs();
            Assert.Equal( side, studio.State.ActiveSide );
        }
    }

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
    public void StatusBarWithRunningWork( string language ) => WithComparisonBar( language,
        ( studio, bar ) =>
    {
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
    } );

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
        Assert.False( Find<Control>( studio, "StudioWork" ).IsVisible );
        Assert.Null( studio.CommandUnavailable( "open-revision" ) );

        gate.Blocked = false;
        Pump( studio.RefreshLiveAsync() );
        Assert.Equal( ControlsText.Format( ReviewText.VisibleChangeCount, 2, 2, "" ), Changes() );
        return;

        string? Changes() => Find<TextBlock>( studio, "StudioChangeCount" ).Text;
    }

    // Issues #61 (one status bar) and #63: in a real window of 1280 DIP a file that is no book was answered by "Could not complete Ope…". The bar is the
    // only place of the reason, so it must be readable there without a pointer, and it must not look like an ordinary message.
    [ AvaloniaTheory( DisplayName = "The status bar shows the whole reason of a failure at every width until the next message" ) ]
    [ InlineData( "en" ) ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void StatusBarShowsFailure( string language ) => WithComparisonBar( language,
        ( studio, bar ) =>
    {
        foreach ( var width in new[]
        {
            1920, 1480, 1280, 1000, 700, 480
        } )
        {
            ResizeStudio( studio, width );
            studio.Files.Pick = ( _, _ ) => Task.FromException<string?>( new InvalidDataException( "End of Central Directory record could not be found in the file that was chosen." ) );
            Execute( studio, "open-revision" );
            studio.UpdateLayout();
            var message = studio.GlobalStatus;
            StatusTexts.Check( studio, bar, $"{width} DIP after a failure", ( TextBlock ) studio.ValidationStatus.Content! );
            Assert.True( message.Classes.Contains( StudioClasses.StatusFailure ) && message.TextLayout.TextLines.All( line => !line.HasCollapsed ) &&
                message.TextLayout.TextLines.Sum( line => line.Length ) >= message.Text!.Length && message.TextLayout.Height <= message.Bounds.Height + 1,
                $"The reason is cut at {width} DIP: {message.Text}" );
            SaveCapture( studio, $"status-failure-{language}-{width}.png" );
            studio.GlobalStatus.Text = ShellText.Saved;
            Assert.False( message.Classes.Contains( StudioClasses.StatusFailure ), "The next message still looks like a failure" );
        }
    } );

    /// <summary>Runs a check on the status bar of a comparison in the language, then restores the language of the interface.</summary>
    private void WithComparisonBar( string language, Action<StudioWindow, Grid> check ) => WithInterfaceLanguageRestored( () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        Execute( studio, "mode-compare" );
        check( studio, studio.GetVisualDescendants().OfType<Grid>().Single( grid => grid.Classes.Contains( StudioClasses.Status ) ) );
        studio.CloseTestSession();
    } );
}
