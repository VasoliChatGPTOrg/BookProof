using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #63 ("equivalent core workflows"): the cover of a book without an image and the merge of styles that all differ ended with an error
    // report instead of their dialog, and no check ran these commands in such a book. Runs whatever the program offers without a book, and
    // with two texts and a selection, and cancels every dialog.
    [ AvaloniaTheory( DisplayName = "Every command that the program offers runs without an error report, and every dialog can be cancelled" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void EveryOfferedCommandRuns( bool withBooks )
    {
        using var reports = new CommandFailureReports( TempDirectory );
        var studio = withBooks ? StudioWithSelection() : StudioWithoutBook();
        List<string> failures = [];
        foreach ( var id in StudioCommandCatalog.Definitions.Select( definition => definition.Id ).Distinct( StringComparer.Ordinal ) )
        {
            // Another interface language hands the workspace to another window, which its own checks follow.
            if ( id.StartsWith( "interface-language", StringComparison.Ordinal ) || !studio.HandlesCommand( id ) || studio.CommandUnavailable( id ) is not null )
                continue;
            var work = studio.ExecuteAsync( id );
            CancelDialogs( studio, id, failures );
            if ( work.Exception is { } error )
            {
                failures.Add( $"{id}: {error}" );
            }
            failures.AddRange( reports.Items.Select( report => $"{id}: {report.Error}" ) );
            reports.Items.Clear();
        }
        Assert.Empty( failures );
        return;

        StudioWindow StudioWithoutBook()
        {
            var window = Track( new StudioWindow( StudioRuntime.Create( configure: services =>
            {
                Scripted( services );
                services.AddSingleton<ICrashReports>( reports );
            } ), "edit" ) );
            window.Show();
            Pump( window.WhenIdleAsync() );
            return window;
        }

        StudioWindow StudioWithSelection()
        {
            var window = OpenComposedStudio( services => services.AddSingleton<ICrashReports>( reports ) );
            Execute( window, "view-code" );
            var editor = FocusRevisionCode( window );
            editor.Select( editor.Text.IndexOf( "Numbers", StringComparison.Ordinal ), "Numbers".Length );
            Dispatcher.UIThread.RunJobs();
            return window;
        }
    }

    /// <summary>Closes the dialogs that a command opens, one after another, until the workspace rests. Reports one that leaves its width to the system.</summary>
    private static void CancelDialogs( StudioWindow studio, string command, List<string> failures )
    {
        for ( var watch = Stopwatch.StartNew(); watch.Elapsed < UiWaitTimeout; Thread.Sleep( 1 ) )
        {
            var idle = studio.WhenIdleAsync();
            Dispatcher.UIThread.RunJobs();
            var dialogs = studio.OwnedWindows.Where( window => window is DialogViewWindow or StudioDialog ).ToArray();
            if ( dialogs.Length == 0 && idle.IsCompleted )
                return;
            foreach ( var dialog in dialogs )
            {
                if ( !dialog.SizeToContent.HasFlag( SizeToContent.Width ) && double.IsNaN( dialog.Width ) )
                {
                    failures.Add( $"{command}: {dialog.Title} has no width of its own" );
                }
                dialog.Close();
            }
        }
        throw new TimeoutException( $"{command} did not end: {studio.GlobalStatus.Text}" );
    }
}
