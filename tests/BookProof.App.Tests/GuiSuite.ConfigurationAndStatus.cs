using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #651. Keep the project status checks against the same localized keys now owned by Shell.
    private sealed class StartupDisposalFailure( Exception failure ) : IModuleStartup
    {
        public void Start()
        {
        }

        public void Dispose() => throw failure;
    }

    private void ConfigurationAndStatus()
    {
        // Issues #58 and #669: a newer update owns the full quiet period even when a previous delay has expired and its
        // continuation is waiting to run. Hold the continuations to exercise that order without racing the UI dispatcher.
        Test( "An expired announcement cannot publish a newer message before its quiet period ends",
            () =>
        {
            using var announcer = new StatusAnnouncer();
            var previous = SynchronizationContext.Current;
            var context = new QueuedAnnouncementContext();
            try
            {
                SynchronizationContext.SetSynchronizationContext( context );
                announcer.Announce( AnnouncementTopic.Save, ShellText.Unsaved );
                var expired = context.Take();
                announcer.Announce( AnnouncementTopic.Save, ShellText.ProjectSaved );
                expired();
                Check( announcer.SpokenCount == 0, "A superseded continuation announced the new message early" );

                var latest = context.Take();
                latest();
                Check( announcer.SpokenCount == 1 && announcer.Region.Text == ShellText.ProjectSaved );
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext( previous );
            }
        } );
        Test( "Save, validation and change selection announce once after updates pause while caret, zoom and position status stay silent",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            var announcer = studio.Announcer;
            Check( AutomationProperties.GetLiveSetting( announcer.Region ) == AutomationLiveSetting.Polite );
            Control[] quietStatus = [ studio.GlobalStatus, studio.PositionStatus, studio.SourcePositionStatus, studio.ZoomLabel, studio.DocumentStatus ];
            foreach ( var status in quietStatus )
            {
                Check( AutomationProperties.GetLiveSetting( status ) == AutomationLiveSetting.Off, status.Name + " announces every update" );
            }

            SettleAnnouncer();
            var settled = announcer.SpokenCount;
            var changes = Find<ListBox>( studio, "StudioChanges" );
            var initial = changes.SelectedIndex;
            Check( initial >= 0 && changes.ItemCount > 1, "The comparison needs two selectable changes" );
            var next = ( initial + 1 ) % changes.ItemCount;
            // Issues #58 and #669: model a burst from the native list. The Next command waits for source navigation,
            // so waiting between selections can leave a genuine quiet period on a busy runner.
            for ( var step = 0; step < 5; step ++ )
            {
                changes.SelectedIndex = step % 2 == 0 ? next : initial;
            }

            Pump( () => studio.SelectedChangeTask );
            SettleAnnouncer();
            var caption = Find<TextBlock>( studio, "StudioCorrectionCaption" ).Text;
            Check( changes.SelectedIndex == next && !string.IsNullOrEmpty( caption ) && announcer.SpokenCount == settled + 1
                && announcer.Region.Text?.Contains( caption, StringComparison.Ordinal ) == true,
                $"Change navigation spoke {announcer.SpokenCount - settled} times: {announcer.Region.Text}" );

            Execute( studio, "mode-edit", "view-code" );
            SettleAnnouncer();
            var selected = announcer.SpokenCount;
            var editor = studio.Views[ studio.State.ActiveSide ].Editors.Values.First();
            for ( var offset = 0; offset < 20; offset ++ )
            {
                editor.CaretOffset = Math.Min( offset * 3, editor.Document.TextLength );
            }
            studio.ZoomSlider.Value += 10;
            SettleAnnouncer();
            Check( announcer.SpokenCount == selected, "Caret and zoom changes reached the screen reader" );

            Pump( studio.SaveProjectToAsync( Path.Combine( TempDirectory, "announced.bookproof" ) ) );
            WaitForUi( () => announcer.Region.Text?.Contains( ShellText.ProjectSaved, StringComparison.Ordinal ) == true );
            SettleAnnouncer();
            var saved = announcer.SpokenCount;
            Execute( studio, "view-split", "view-code" );
            SettleAnnouncer();
            Check( announcer.SpokenCount == saved, "An unchanged save state was announced again" );
            return;

            void SettleAnnouncer()
            {
                var until = DateTime.UtcNow + StatusAnnouncer.QuietPeriod * 2;
                while ( DateTime.UtcNow < until )
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep( 5 );
                }
            }
        } );
        Test( "Embedded settings work without an external JSON file and create independent workspaces",
            () =>
        {
            using var first = StudioRuntime.Create( configurationDirectory: TempDirectory );
            using var second = StudioRuntime.Create( configurationDirectory: TempDirectory );
            Check( !File.Exists( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ) ) );
            Check( first.Options.Window.Width == 1480 && first.Options.Timing.FindMilliseconds == 180 && first.Options.Pdf.CacheBytes == 48L * 1024 * 1024 );
            Check( !ReferenceEquals( first.Analysis, second.Analysis ) && !ReferenceEquals( first.Search, second.Search ) && !ReferenceEquals( first.Pdf, second.Pdf ) );
        } );

        // #645 and #602: the generated edition manifest must bind the very same registry to the runtime and its window.
        Test( "Workspace composition supplies the window with its own findings registry",
            () =>
        {
            var registry = new FindingsRegistry();
            var runtime = StudioRuntime.Create( configurationDirectory: TempDirectory, configure: services =>
            {
                Check( services.Count( service => service.ServiceType == typeof( FindingsRegistry ) ) == 1 );
                services.AddSingleton( registry );
            } );
            var window = Track( new StudioWindow( runtime, "edit" ) );
            window.Show();
            Check( ReferenceEquals( window.Findings, registry ) && ReferenceEquals( runtime.Findings, registry ) );
            window.CloseTestSession();
        } );

        // Issue #645: the workspace can fail to resolve its configuration after the module container started.
        // A later rollback failure must not replace that original reason.
        Test( "Workspace composition reports both configuration failure and module rollback failure",
            () =>
            {
                var setup = new InvalidOperationException( "Fixture options failed." );
                var rollback = new InvalidOperationException( "Fixture disposal failed." );
                try
                {
                    using var unexpected = StudioRuntime.Create( configurationDirectory: TempDirectory,
                        configure: services =>
                    {
                        services.AddSingleton<IOptions<StudioOptions>>( _ => throw setup );
                        services.AddSingleton<IModuleStartup>( _ => new StartupDisposalFailure( rollback ) );
                    } );
                }
                catch ( AggregateException error )
                {
                    Check( error.InnerExceptions.SequenceEqual( [ setup, rollback ] ), "Workspace rollback did not preserve both failures in order" );
                    return;
                }
                throw new CheckFailedException( "Workspace composition returned a runtime after configuration failed" );
            } );

        // Issue #499 (TD-52): StudioOptions is bound by the configuration binding generator instead of the reflection binder.
        // The generator skips a member it cannot assign without any diagnostic, so every embedded setting is overridden with a
        // different valid value and must reach its option, including settings whose code default equals the embedded one.
        Test( "Generated application configuration binding gives every embedded setting to its option",
            () =>
        {
            using var embedded = typeof( StudioRuntime ).Assembly.GetManifestResourceStream( StudioRuntime.EmbeddedSettingsName )!;
            var settings = JsonNode.Parse( embedded )!.AsObject();
            var groups = settings[ StudioOptions.SectionName ]!.AsObject();
            foreach ( var ( _, group ) in groups )
            {
                foreach ( var ( name, value ) in group!.AsObject().ToArray() )
                {
                    group[ name ] = value!.GetValue<decimal>() - 1;
                }
            }
            File.WriteAllText( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ), settings.ToJsonString() );
            using var runtime = StudioRuntime.Create( configurationDirectory: TempDirectory );
            // Issue #446 (print preview): the preview's refresh delay, image cache and display calibration are a fifth typed
            // option group, Print; TD-52 (#499) counted the four groups that existed then. Every setting of every group,
            // the new one included, must still reach its option.
            Check( groups.Count == 5, "The embedded settings no longer hold the five option groups" );
            foreach ( var ( groupName, group ) in groups )
            {
                var options = typeof( StudioOptions ).GetProperty( groupName )!.GetValue( runtime.Options )!;
                foreach ( var ( name, value ) in group!.AsObject() )
                {
                    var bound = BoundOption( options, name );
                    Check( bound is not null && Convert.ToDecimal( bound, CultureInfo.InvariantCulture ) == value!.GetValue<decimal>(), $"{groupName}:{name} did not reach its option" );
                }
            }
        } );

        Test( "Partial JSON overrides reach the window while preserving embedded defaults and injected services",
            () =>
        {
            File.WriteAllText( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ), """{"Studio":{"Window":{"Width":1250},"Timing":{"FindMilliseconds":25},"Pdf":{"CachedPages":1}}}""" );
            var analysis = new ReviewAnalysis();
            using var runtime = ScriptedRuntime( analysis, TempDirectory );
            var studio = Track( new StudioWindow( runtime ) );
            Check( studio is { Width: 1250, MinWidth: 480, Options: { Timing.FindMilliseconds: 25, Pdf.CachedPages: 1 } } );
            Check( ReferenceEquals( runtime.Analysis, analysis ) && ReferenceEquals( studio.PdfRenderer, runtime.Pdf ) );
            studio.Show();
            studio.CloseTestSession();
            try
            {
                _ = runtime.Pdf.GetAsync( 1 );
                Check( false, "Closing the workspace must dispose its native cache." );
            }
            catch ( ObjectDisposedException )
            {
            }
        } );

        Test( "Invalid or malformed application configuration fails before a workspace can start",
            () =>
        {
            foreach ( var json in new[]
            {
                """{"Studio":{"Window":{"Width":-1}}}""",
                """{"Studio":{"Timing":{"PositionMilliseconds":-1}}}""",
                """{"Studio":{"Pdf":{"ConcurrentRenders":0}}}""",
                """{"Studio":{"Pdf":{"PreviewDpi":100000}}}"""
            } )
            {
                File.WriteAllText( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ), json );
                try
                {
                    using var unexpected = StudioRuntime.Create( configurationDirectory: TempDirectory );
                    Check( false, "Invalid options must not fall back silently." );
                }
                catch ( OptionsValidationException error )
                {
                    Check( error.Failures.Contains( UiText.InvalidConfiguration ) );
                }
            }
            File.WriteAllText( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ), "{" );
            try
            {
                using var unexpected = StudioRuntime.Create( configurationDirectory: TempDirectory );
                Check( false, "Malformed JSON must not be accepted." );
            }
            catch ( InvalidDataException )
            {
            }
        } );

        // Provenance: the originating issue is unresolved; 8f214cf4 is the earliest commit found for these assertions.
        // The interface text is Serbian under a Serbian culture and neutral English under one without a catalog, and
        // every template of the application's catalog parses as a composite format. #649 with the owner direction of
        // 2026-12-15 under #644: the Current HTML caption is read from the catalog of the shared controls, which owns
        // it now; the translated and the fallback text it must show are unchanged.
        Test( "UI resources translate Serbian, fall back to neutral English and keep every format template valid",
            () =>
        {
            var previous = CultureInfo.CurrentUICulture;
            try
            {
                CheckInterfaceText( "sr-Latn-RS", "Nijedan dokument nije izabran", "Trenutni HTML",
                    "PDF · scan.pdf · Samo za čitanje · PDF strana 7 od 286 · Originalne boje skena" );
                foreach ( var culture in new[] { CultureInfo.CurrentUICulture, CultureInfo.GetCultureInfo( "de-DE" ) } )
                {
                    var resources = UiText.Resources.GetResourceSet( culture, true, true )!;
                    foreach ( DictionaryEntry entry in resources )
                    {
                        if ( entry.Value is string text )
                        {
                            _ = CompositeFormat.Parse( text );
                        }
                    }
                }

                CheckInterfaceText( "de-DE", "No document selected", "Current HTML", "PDF · scan.pdf · Read-only · PDF page 7 of 286 · Original scan colors" );
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }

            return;

            void CheckInterfaceText( string culture, string noDocument, string currentHtml, string pdfStatus )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
                Check( UiText.NoDocumentSelected == noDocument && ControlsText.CurrentHtml == currentHtml );
                Check( UiText.Format( UiText.PdfDocumentStatus, "scan.pdf", 7, 286, PdfEvidenceText.PdfOriginalColors ) == pdfStatus );
            }
        } );

        Test( "Document status preserves every draft/read-only/invalid state and comparison explanation",
            () =>
        {
            var cases = new[]
            {
                ( true, false, true, "Read-only · Invalid source" ),
                ( true, true, true, "Read-only · Invalid source" ),
                ( false, true, true, "Invalid draft" ),
                ( false, false, true, "Invalid source" ),
                ( false, true, false, "Draft" ),
                ( true, true, false, "Draft" ),
                ( true, false, false, "Read-only" ),
                ( false, false, false, "Editable" )
            };
            foreach ( var ( readOnly, modified, invalid, expected ) in cases )
            {
                Check( DocumentEditState.Caption( readOnly, modified, invalid ) == expected );
            }
            var buffer = new SourceBuffer( BookSide.Revision, "chapter.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><body/></html>", false );
            buffer.Update( "<html" );
            var text = DocumentStatusText.Book( BookSide.Revision, buffer.Path, buffer, EditorView.Split, BookViewScope.CurrentHtml );
            Check( text.StartsWith( "Revision · chapter.xhtml · Invalid draft · Split · Current HTML", StringComparison.Ordinal ) && text.EndsWith( buffer.Error!, StringComparison.Ordinal ) );
            Check( DocumentStatusText.ComparisonHelp( WorkMode.Edit, true, false, EditorView.Code, buffer ).Length == 0 );
            Check( DocumentStatusText.ComparisonHelp( WorkMode.Compare, true, true, EditorView.Design, buffer ).Length == 0 );
            Check( DocumentStatusText.ComparisonHelp( WorkMode.Compare, true, false, EditorView.Code, buffer ) == UiText.CodeComparisonHelp );
            Check( DocumentStatusText.ComparisonHelp( WorkMode.Compare, true, false, EditorView.Split, buffer ) == UiText.DraftComparisonHelp );
        } );

        Test( "Source status identifies raw encoding, draft export encoding and analysis limits without changing bytes",
            () =>
        {
            var book = Sample( "revision.epub" );
            var bytes = Snapshot( book );
            var buffer = new SourceBuffer( BookSide.Revision, "book.xhtml", book.GetDocumentSource( "book.xhtml" ), false );
            var committed = DocumentStatusText.Source( book, buffer.Path, buffer, 4, 12, false, null );
            Check( committed.Text == "XHTML · UTF-8 · Source 4:12" && committed.Detail == committed.Text );
            buffer.Update( "<html" );
            var draft = DocumentStatusText.Source( book, buffer.Path, buffer, 5, 3, true, "Analysis failed" );
            Check( draft.Text == "XHTML · UTF-8 on Apply · Source 5:3 · folding/highlight region limit reached · folding/matching unavailable" );
            Check( draft.Detail.EndsWith( Environment.NewLine + "Analysis failed", StringComparison.Ordinal ) && Preserved( book, bytes ) );
        } );

        Test( "Interpolated crash reports preserve field names, round-trip UTC and exact exception text",
            () =>
        {
            var now = new DateTimeOffset( 2026, 11, 18, 0, 1, 2, TimeSpan.Zero );
            var error = new InvalidOperationException( "Mixed lines\r\nnext\nlast", new ArgumentException( "Inner cause" ) );
            var text = CrashReportText.Create( error, "Test origin", true, now, "1.2.3.4" );
            Check( text.StartsWith( "BookProof crash report" + Environment.NewLine, StringComparison.Ordinal ) );
            Check( text.Contains( $"UTC: {now:O}" + Environment.NewLine, StringComparison.Ordinal ) );
            Check( text.Contains( "Application version: 1.2.3.4" + Environment.NewLine + "Origin: Test origin" + Environment.NewLine + "Process terminating: True", StringComparison.Ordinal ) );
            Check( text.EndsWith( "Exception and inner exceptions:" + Environment.NewLine + error + Environment.NewLine, StringComparison.Ordinal ) );
        } );
    }

    private sealed class QueuedAnnouncementContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<Action> _continuations = new();

        public override void Post( SendOrPostCallback callback, object? state ) => _continuations.Enqueue( () => callback( state ) );

        internal Action Take()
        {
            if ( !SpinWait.SpinUntil( () => !_continuations.IsEmpty, UiWaitTimeout ) || !_continuations.TryDequeue( out var continuation ) )
            {
                throw new TimeoutException( "The announcement did not resume after the quiet period" );
            }
            return continuation;
        }
    }

    /// <summary>
    /// Reads the option that a setting named <paramref name="name"/> binds to by reflection, independently of the binding
    /// generator under test (TD-52, #499), so a new setting of any option group is checked without being listed.
    /// </summary>
    [ UnconditionalSuppressMessage( "Trimming", "IL2075:DynamicallyAccessedMembers", Justification = "TD-75 (#621): the check discovers the " +
        "properties of every option group by reflection on purpose; the test executable is never trimmed." ) ]
    private static object? BoundOption( object options, string name ) => options.GetType().GetProperty( name )?.GetValue( options );
}
