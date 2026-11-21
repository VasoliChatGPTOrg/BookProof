using Microsoft.Extensions.DependencyInjection;
using CultureInfo = System.Globalization.CultureInfo;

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
            using var reports = new CommandFailureReports( temp );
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

        Test( "Unexpected command exceptions write complete nonfatal crash reports and expose their location instead of a raw message",
            () =>
        {
            using var reports = new CommandFailureReports( temp );
            var studio = FailureWorkspace( reports );
            foreach ( var error in new Exception[]
            {
                new InvalidOperationException( "Unexpected fixture operation", new ArgumentException( "Fixture inner cause" ) ),
                new NullReferenceException( "Unexpected fixture reference" )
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
        } );

        Test( "Canceled commands preserve status books and command availability without reporting failure",
            () =>
        {
            using var reports = new CommandFailureReports( temp );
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
}
