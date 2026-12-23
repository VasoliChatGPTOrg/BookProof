using System.Xml;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.BookModel.Localization;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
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

    [ AvaloniaFact( DisplayName = "Expected command failures use localized command context without producing a crash report" ) ]
    public void ExpectedCommandFailuresUseLocalizedCommandContext()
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
                    new XmlException( "Invalid fixture XML" ),
                    new BookOperationRefusedException( "Stale fixture selection" )
                } )
                {
                    studio.Files.Pick = ( _, _ ) => Task.FromException<string?>( error );
                    Execute( studio, "open-revision" );
                    var title = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "open-revision" ).Title;
                    Assert.True( title == ShellText.OpenEpub, "The command catalog retained another interface language" );
                    // #521 and AGENTS.md ("user-facing errors belong in the owning localization catalog"): a reason that no catalog knows, as
                    // these invented ones, now stands whole behind words of the interface; a refusal of BookProof stays as it is.
                    var reason = error is BookOperationRefusedException ? error.Message : UiText.Format( BookModelErrors.SystemReason, error.Message );
                    Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.CommandFailedMessage, title, reason ), "An expected failure lost localized command context" );
                }

                Assert.True( reports.Items.Count == 0, "An expected command refusal produced a crash report" );
                studio.CloseTestSession();
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // Issue #204 (TD-19): command failures are caught per handler, and an unexpected exception, a null reference
    // failure included, writes a complete nonfatal crash report whose location the status shows instead of a raw
    // message. Issue #512 (TD-65): the runtime raises that null reference failure, since CA2201 reserves constructing
    // it.
    [ AvaloniaFact( DisplayName = "Unexpected command exceptions write complete nonfatal crash reports and expose their location instead of a raw message" ) ]
    public void UnexpectedCommandExceptionsWriteReports()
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
            Assert.True( ReferenceEquals( report.Error, error ) && report.Path is not null && File.Exists( report.Path ), "An unexpected command failure bypassed the crash writer" );
            var text = File.ReadAllText( report.Path! );
            Assert.True( text.Contains( error.ToString(), StringComparison.Ordinal ) && text.Contains( "Process terminating: False", StringComparison.Ordinal ), "The report lost the stack/inner cause or incorrectly marked a handled command fatal" );
            var title = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "open-revision" ).Title;
            Assert.True( report.Origin.Contains( title, StringComparison.Ordinal ) && studio.GlobalStatus.Text == UiText.Format( ShellText.UnexpectedCommandFailureWithReport, title, report.Path ), "The unexpected failure did not identify its command and report" );
        }

        Assert.True( reports.Items.Count == 2, "An unexpected command was reported more than once" );
        studio.CloseTestSession();
        return;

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
    }

    [ AvaloniaFact( DisplayName = "A failure after the first await of an event handler reaches the failure report and status instead of the dispatcher" ) ]
    public void FailureAfterFirstAwaitReachesReport()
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
            Assert.True( report.Path is not null && report.Origin.Contains( UiText.InterfaceEventOperation, StringComparison.Ordinal )
                && studio.GlobalStatus.Text == UiText.Format( ShellText.UnexpectedCommandFailureWithReport, UiText.InterfaceEventOperation, report.Path ),
                "An event failure did not identify the interface action and its report" );
        }

        Assert.True( reports.Items.Count == 2, "An event failure was reported more than once" );
        dialog.Close();
        Pump( showing );
    }

    [ AvaloniaFact( DisplayName = "Repeated recovered errors share one counted error report while distinct and fatal errors keep their own" ) ]
    public void RepeatedRecoveredErrorsShareOneCountedErrorReport()
    {
        const string origin = "Workspace operation: Repeated fixture";
        using var reports = new CommandFailureReports( Path.Combine( TempDirectory, "repeated-errors" ) );

        var first = Thrown( "Repeated fixture failure" );
        var path = reports.Record( first, origin );
        Assert.True( path is not null && reports.Record( first, origin ) == path, "Reporting one exception again did not reuse its report" );
        for ( var occurrence = 2; occurrence <= 300; occurrence ++ )
        {
            Assert.True( reports.Record( Thrown( "Repeated fixture failure" ), origin ) == path, "A repeated recovered error wrote another report" );
        }

        var distinct = reports.Record( Thrown( "Different fixture failure" ), origin );
        Assert.True( distinct is not null && distinct != path, "A distinct recovered error was merged into another report" );
        CrashReporting.WriteRepeatedErrors();
        var folder = Path.GetDirectoryName( path )!;
        var text = File.ReadAllText( path );
        Assert.True( Directory.GetFiles( folder, "BookProof-error-*.txt" ).Length == 2 && Directory.GetFiles( folder, "BookProof-crash-*.txt" ).Length == 0,
            "Recovered errors were not grouped into one error report per failure" );
        Assert.True( text.StartsWith( "BookProof error report", StringComparison.Ordinal ) && text.Contains( "Occurrences: 300", StringComparison.Ordinal )
            && text.Contains( "Process terminating: False", StringComparison.Ordinal ) && text.Contains( first.ToString(), StringComparison.Ordinal ),
            "The grouped report lost its count, recovered state or complete stack" );

        var fatal = CrashReporting.Record( first, origin, true );
        Assert.True( fatal is not null && fatal != path && Path.GetFileName( fatal ).StartsWith( "BookProof-crash-", StringComparison.Ordinal )
            && File.ReadAllText( fatal ).Contains( "Process terminating: True", StringComparison.Ordinal ) && CrashReporting.Record( first, origin, true ) == fatal,
            "A terminating failure did not keep its own crash report" );
        return;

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
    }

    [ AvaloniaFact( DisplayName = "Canceled commands preserve status books and command availability without reporting failure" ) ]
    public void CanceledCommandsReportNoFailure()
    {
        using var reports = new CommandFailureReports( TempDirectory );
        var studio = FailureWorkspace( reports );
        studio.GlobalStatus.Text = "Fixture status before cancellation";
        var version = studio.Session.ChangeVersion;
        studio.Files.Pick = ( _, _ ) => Task.FromCanceled<string?>( new CancellationToken( true ) );
        Execute( studio, "open-revision" );
        Assert.True( studio.GlobalStatus.Text == "Fixture status before cancellation" && studio.Session.ChangeVersion == version && studio.Session.Project.After is null,
            "Cancellation changed the status or loaded book" );
        Assert.True( reports.Items.Count == 0 && studio.SearchCommandsFor( ShellText.OpenEpub ).Any( match => match is { Id: "open-revision", DisabledReason: null } ), "Cancellation reported a crash or left the command disabled" );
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
