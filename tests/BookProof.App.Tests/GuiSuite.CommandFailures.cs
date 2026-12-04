using Microsoft.Extensions.DependencyInjection;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private StudioWindow FailureWorkspace( ICrashReports reports )
    {
        var runtime = StudioRuntime.Create( configure: services =>
        {
            Scripted( services );
            services.AddSingleton( reports );
        } );
        var studio = Track( new StudioWindow( runtime, "edit" ) );
        studio.Show();
        return studio;
    }

    private void CommandFailureChecks()
    {
        Test( "Expected command failures use localized command context without producing a crash report",
            () =>
        {
            using var reports = new CommandFailureReports( TempDirectory );
            var previous = CultureInfo.CurrentUICulture;
            try
            {
                foreach ( var language in new[] { "en", "sr-Latn" } )
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                    var studio = FailureWorkspace( reports );
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                    foreach ( var error in new Exception[]
                    {
                        new IOException( "Missing fixture file" ),
                        new InvalidDataException( "Invalid fixture archive" ),
                        new UnauthorizedAccessException( "Fixture access refused" ),
                        new System.Xml.XmlException( "Invalid fixture XML" ),
                        new BookOperationRefusedException( "Stale fixture selection" )
                    } )
                    {
                        studio.Files.Pick = ( _, _ ) => Task.FromException<string?>( error );
                        Execute( studio, "open-revision" );
                        var title = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "open-revision" ).Title;
                        Check( title == UiText.OpenEpub, "The command catalog retained another interface language" );
                        Check( studio.GlobalStatus.Text == UiText.Format( UiText.CommandFailedMessage, title, error.Message ), "An expected failure lost localized command context" );
                    }

                    Check( reports.Items.Count == 0, "An expected command refusal produced a crash report" );
                    studio.CloseTestSession();
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }
        } );

        // Issue #204 (TD-19): command failures are caught per handler, and an unexpected exception, a null reference
        // failure included, writes a complete nonfatal crash report whose location the status shows instead of a raw
        // message. Issue #512 (TD-65): the runtime raises that null reference failure, since CA2201 reserves constructing
        // it.
        Test( "Unexpected command exceptions write complete nonfatal crash reports and expose their location instead of a raw message",
            () =>
        {
            using var reports = new CommandFailureReports( TempDirectory );
            var studio = FailureWorkspace( reports );
            foreach ( var error in new Exception[]
            {
                new InvalidOperationException( "Unexpected fixture operation", new ArgumentException( "Fixture inner cause" ) ),
                RuntimeNullReference()
            } )
            {
                studio.Files.Pick = ( _, _ ) => Task.FromException<string?>( error );
                Execute( studio, "open-revision" );
                var report = reports.Items.Last();
                Check( ReferenceEquals( report.Error, error ) && report.Path is not null && File.Exists( report.Path ), "An unexpected command failure bypassed the crash writer" );
                var text = File.ReadAllText( report.Path! );
                Check( text.Contains( error.ToString(), StringComparison.Ordinal ) && text.Contains( "Process terminating: False", StringComparison.Ordinal ), "The report lost the stack/inner cause or incorrectly marked a handled command fatal" );
                var title = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "open-revision" ).Title;
                Check( report.Origin.Contains( title, StringComparison.Ordinal ) && studio.GlobalStatus.Text == UiText.Format( UiText.UnexpectedCommandFailureWithReport, title, report.Path ), "The unexpected failure did not identify its command and report" );
            }

            Check( reports.Items.Count == 2, "An unexpected command was reported more than once" );
            studio.CloseTestSession();

            // The runtime raises the null reference failure of a programming error; CA2201 reserves its construction (#512).
            static NullReferenceException RuntimeNullReference()
            {
                object? missing = null;
                try
                {
                    _ = missing!.GetHashCode();
                }
                catch ( NullReferenceException error )
                {
                    return error;
                }

                throw new CheckFailedException( "Dereferencing a missing object raised no null reference failure" );
            }
        } );

        Test( "A failure after the first await of an event handler reaches the failure report and status instead of the dispatcher",
            () =>
        {
            using var reports = new CommandFailureReports( TempDirectory );
            var studio = FailureWorkspace( reports );
            var dialog = Track( new EventFailureDialog() );
            var showing = dialog.ShowDialog( studio );
            Dispatcher.UIThread.RunJobs();
            var window = new Button();
            var windowFailure = new TaskCompletionSource();
            window.Click += ( _, _ ) => studio.Events.Start( () => windowFailure.Task );
            foreach ( var ( source, failure ) in new[]
            {
                ( window, windowFailure ), ( dialog.Trigger, dialog.Failure )
            } )
            {
                var error = new InvalidOperationException( "Unexpected fixture event failure" );
                source.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                failure.SetException( error );
                WaitForUi( () => reports.Items.Count > 0 && ReferenceEquals( reports.Items.Last().Error, error ), () => studio.GlobalStatus.Text ?? "" );
                var report = reports.Items.Last();
                Check( report.Path is not null && report.Origin.Contains( UiText.InterfaceEventOperation, StringComparison.Ordinal )
                    && studio.GlobalStatus.Text == UiText.Format( UiText.UnexpectedCommandFailureWithReport, UiText.InterfaceEventOperation, report.Path ),
                    "An event failure did not identify the interface action and its report" );
            }

            Check( reports.Items.Count == 2, "An event failure was reported more than once" );
            dialog.Close();
            Pump( showing );
            studio.CloseTestSession();
        } );

        Test( "Repeated recovered errors share one counted error report while distinct and fatal errors keep their own",
            () =>
        {
            const string origin = "Workspace operation: Repeated fixture";
            using var reports = new CommandFailureReports( Path.Combine( TempDirectory, "repeated-errors" ) );
            static Exception Thrown( string message )
            {
                try
                {
                    throw new InvalidOperationException( message );
                }
                catch ( InvalidOperationException error )
                {
                    return error;
                }
            }

            var first = Thrown( "Repeated fixture failure" );
            var path = reports.Record( first, origin );
            Check( path is not null && reports.Record( first, origin ) == path, "Reporting one exception again did not reuse its report" );
            for ( var occurrence = 2; occurrence <= 300; occurrence ++ )
            {
                Check( reports.Record( Thrown( "Repeated fixture failure" ), origin ) == path, "A repeated recovered error wrote another report" );
            }

            var distinct = reports.Record( Thrown( "Different fixture failure" ), origin );
            Check( distinct is not null && distinct != path, "A distinct recovered error was merged into another report" );
            CrashReporting.WriteRepeatedErrors();
            var folder = Path.GetDirectoryName( path )!;
            var text = File.ReadAllText( path! );
            Check( Directory.GetFiles( folder, "BookProof-error-*.txt" ).Length == 2 && Directory.GetFiles( folder, "BookProof-crash-*.txt" ).Length == 0,
                "Recovered errors were not grouped into one error report per failure" );
            Check( text.StartsWith( "BookProof error report", StringComparison.Ordinal ) && text.Contains( "Occurrences: 300", StringComparison.Ordinal )
                && text.Contains( "Process terminating: False", StringComparison.Ordinal ) && text.Contains( first.ToString(), StringComparison.Ordinal ),
                "The grouped report lost its count, recovered state or complete stack" );

            var fatal = CrashReporting.Record( first, origin, true );
            Check( fatal is not null && fatal != path && Path.GetFileName( fatal ).StartsWith( "BookProof-crash-", StringComparison.Ordinal )
                && File.ReadAllText( fatal ).Contains( "Process terminating: True", StringComparison.Ordinal ) && CrashReporting.Record( first, origin, true ) == fatal,
                "A terminating failure did not keep its own crash report" );
        } );

        Test( "Canceled commands preserve status books and command availability without reporting failure",
            () =>
        {
            using var reports = new CommandFailureReports( TempDirectory );
            var studio = FailureWorkspace( reports );
            studio.GlobalStatus.Text = "Fixture status before cancellation";
            var version = studio.Session.ChangeVersion;
            studio.Files.Pick = ( _, _ ) => Task.FromCanceled<string?>( new CancellationToken( true ) );
            Execute( studio, "open-revision" );
            Check( studio.GlobalStatus.Text == "Fixture status before cancellation" && studio.Session.ChangeVersion == version && studio.Session.Project.After is null,
                "Cancellation changed the status or loaded book" );
            Check( reports.Items.Count == 0 && studio.SearchCommandsFor( UiText.OpenEpub ).Any( match => match.Id == "open-revision" && match.DisabledReason is null ), "Cancellation reported a crash or left the command disabled" );
            studio.CloseTestSession();
        } );
    }

    /// <summary>A dialog whose button starts work that fails after its first await, as a dialog event handler can.</summary>
    private sealed class EventFailureDialog : StudioDialog
    {
        internal Button Trigger { get; } = new();

        internal TaskCompletionSource Failure { get; } = new();

        internal EventFailureDialog()
        {
            Trigger.Click += ( _, _ ) => Events.Start( () => Failure.Task );
            Content = Trigger;
        }
    }
}
