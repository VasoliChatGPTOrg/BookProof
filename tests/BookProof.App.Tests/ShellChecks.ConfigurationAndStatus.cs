using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #651. Keep the project status checks against the same localized keys now owned by Shell.
    private sealed class StartupDisposalFailure( Exception failure ) : IModuleStartup
    {
        public void Start()
        {
        }

        public void Dispose() => throw failure;
    }

    [ AvaloniaFact( DisplayName = "Save, validation and change selection announce once after updates pause while caret, zoom and position status stay silent" ) ]
    public void StatusAnnouncementsWaitForPause()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        var announcer = studio.Announcer;
        Assert.Equal( AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting( announcer.Region ) );
        Control[] quietStatus = [ studio.GlobalStatus, studio.PositionStatus, studio.SourcePositionStatus, studio.ZoomLabel, studio.DocumentStatus ];
        foreach ( var status in quietStatus )
        {
            Assert.True( AutomationProperties.GetLiveSetting( status ) == AutomationLiveSetting.Off, status.Name + " announces every update" );
        }

        SettleAnnouncer();
        var settled = announcer.SpokenCount;
        var changes = Find<ListBox>( studio, "StudioChanges" );
        var initial = changes.SelectedIndex;
        Assert.True( initial >= 0 && changes.ItemCount > 1, "The comparison needs two selectable changes" );
        var next = ( initial + 1 ) % changes.ItemCount;
        // Issues #58 and #669: model a burst from the native list. The Next command waits for source navigation,
        // so waiting between selections can leave a genuine quiet period on a busy runner.
        for ( var step = 0; step < 5; step ++ )
        {
            changes.SelectedIndex = step % 2 == 0 ? next : initial;
        }

        Pump( studio.WhenIdleAsync() );
        SettleAnnouncer();
        var caption = Find<TextBlock>( studio, "StudioCorrectionCaption" ).Text;
        Assert.True( changes.SelectedIndex == next && !string.IsNullOrEmpty( caption ) && announcer.SpokenCount == settled + 1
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
        Assert.True( announcer.SpokenCount == selected, "Caret and zoom changes reached the screen reader" );

        Pump( studio.SaveProjectToAsync( Path.Combine( TempDirectory, "announced.bookproof" ) ) );
        WaitForUi( () => announcer.Region.Text?.Contains( ShellText.ProjectSaved, StringComparison.Ordinal ) == true );
        SettleAnnouncer();
        var saved = announcer.SpokenCount;
        Execute( studio, "view-split", "view-code" );
        SettleAnnouncer();
        Assert.True( announcer.SpokenCount == saved, "Showing a document again was announced: " + announcer.Region.Text );
    }

    private static void SettleAnnouncer()
    {
        var until = DateTime.UtcNow + StatusAnnouncer.QuietPeriod * 2;
        while ( DateTime.UtcNow < until )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 5 );
        }
    }

    // Issue #709, "native screen readers", and WCAG 2.2, 4.1.3: the status bar is the only place that says why a command did not run, why an operation failed
    // and what a command did, and the focus does not go there.
    [ AvaloniaFact( DisplayName = "A refused command, a failure and the result of a command reach the screen reader" ) ]
    public void OutcomesReachTheScreenReader()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        SettleAnnouncer();
        for ( var attempt = 0; attempt < 2; attempt ++ )
        {
            var spoken = studio.Announcer.SpokenCount;
            Execute( studio, "indent-list" );
            SettleAnnouncer();
            Assert.Equal( studio.CommandUnavailable( "indent-list" ), studio.Announcer.Region.Text );
            Assert.Equal( spoken + 1, studio.Announcer.SpokenCount );
        }

        studio.ReportEventFailure( new InvalidDataException( "The probe has failed." ) );
        SettleAnnouncer();
        Assert.True( studio.Announcer.Region.Text == studio.GlobalStatus.Text && studio.GlobalStatus.Text?.Contains( "The probe has failed.", StringComparison.Ordinal ) == true,
            "A failure stayed silent: " + studio.Announcer.Region.Text );

        Execute( studio, "workspace-reading" );
        SettleAnnouncer();
        Assert.Equal( studio.GlobalStatus.Text, studio.Announcer.Region.Text );
    }

    [ AvaloniaFact( DisplayName = "Embedded settings work without an external JSON file and create independent workspaces" ) ]
    public void EmbeddedSettingsWorkWithoutExternalJsonFile()
    {
        using var first = StudioRuntime.Create( configurationDirectory: TempDirectory );
        using var second = StudioRuntime.Create( configurationDirectory: TempDirectory );
        Assert.False( File.Exists( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ) ) );
        Assert.True( first.Options.Window.Width == 1480 && first.Options.Timing.FindMilliseconds == 180 && first.Options.Pdf.CacheBytes == 48L * 1024 * 1024 );
        Assert.True( !ReferenceEquals( first.Analysis, second.Analysis ) && !ReferenceEquals( first.Search, second.Search ) && !ReferenceEquals( first.Pdf, second.Pdf ) );
    }

    // #645 and #602: the generated edition manifest must bind the very same registry to the runtime and its window.
    [ AvaloniaFact( DisplayName = "Workspace composition supplies the window with its own findings registry" ) ]
    public void WindowHasItsOwnFindingsRegistry()
    {
        var registry = new FindingsRegistry();
        var runtime = StudioRuntime.Create( configurationDirectory: TempDirectory, configure: services =>
        {
            Assert.Single( services.Select( service => service.ServiceType ), typeof( FindingsRegistry ) );
            services.AddSingleton( registry );
        } );
        var window = Track( new StudioWindow( runtime, "edit" ) );
        window.Show();
        Assert.True( ReferenceEquals( window.Findings, registry ) && ReferenceEquals( runtime.Findings, registry ) );
    }

    // Issue #645: the workspace can fail to resolve its configuration after the module container started.
    // A later rollback failure must not replace that original reason.
    [ AvaloniaFact( DisplayName = "Workspace composition reports both configuration failure and module rollback failure" ) ]
    public void WorkspaceCompositionReportsBothFailures()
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
            Assert.True( error.InnerExceptions.SequenceEqual( [ setup, rollback ] ), "Workspace rollback did not preserve both failures in order" );
            return;
        }
        throw new CheckFailedException( "Workspace composition returned a runtime after configuration failed" );
    }

    // Issue #499 (TD-52): StudioOptions is bound by the configuration binding generator instead of the reflection binder.
    // The generator skips a member it cannot assign without any diagnostic, so every embedded setting is overridden with a
    // different valid value and must reach its option, including settings whose code default equals the embedded one.
    [ AvaloniaFact( DisplayName = "Generated application configuration binding gives every embedded setting to its option" ) ]
    public void ConfigurationBindingGivesEverySetting()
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
        Assert.True( groups.Count == 5, "The embedded settings no longer hold the five option groups" );
        foreach ( var ( groupName, group ) in groups )
        {
            var options = typeof( StudioOptions ).GetProperty( groupName )!.GetValue( runtime.Options )!;
            foreach ( var ( name, value ) in group!.AsObject() )
            {
                var bound = BoundOption( options, name );
                Assert.True( bound is not null && Convert.ToDecimal( bound, CultureInfo.InvariantCulture ) == value!.GetValue<decimal>(), $"{groupName}:{name} did not reach its option" );
            }
        }
    }

    [ AvaloniaFact( DisplayName = "Partial JSON overrides reach the window while preserving embedded defaults and injected services" ) ]
    public void PartialJsonOverridesReachWindow()
    {
        File.WriteAllText( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ), """{"Studio":{"Window":{"Width":1250},"Timing":{"FindMilliseconds":25},"Pdf":{"CachedPages":1}}}""" );
        var analysis = new ReviewAnalysis();
        using var runtime = ScriptedRuntime( analysis, TempDirectory );
        var studio = Track( new StudioWindow( runtime ) );
        Assert.True( studio is { Width: 1250, MinWidth: 480, Options: { Timing.FindMilliseconds: 25, Pdf.CachedPages: 1 } } );
        Assert.True( ReferenceEquals( runtime.Analysis, analysis ) && ReferenceEquals( studio.PdfPages.Renderer, runtime.Pdf ) );
        studio.Show();
        studio.CloseTestSession();
        try
        {
            _ = runtime.Pdf.GetAsync( 1 );
            Assert.Fail( "Closing the workspace must dispose its native cache." );
        }
        catch ( ObjectDisposedException )
        {
        }
    }

    [ AvaloniaFact( DisplayName = "Invalid or malformed application configuration fails before a workspace can start" ) ]
    public void InvalidOrMalformedApplicationConfigurationFails()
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
                Assert.Fail( "Invalid options must not fall back silently." );
            }
            catch ( OptionsValidationException error )
            {
                Assert.Contains( UiText.InvalidConfiguration, error.Failures );
            }
        }
        File.WriteAllText( Path.Combine( TempDirectory, StudioRuntime.SettingsFileName ), "{" );
        try
        {
            using var unexpected = StudioRuntime.Create( configurationDirectory: TempDirectory );
            Assert.Fail( "Malformed JSON must not be accepted." );
        }
        catch ( InvalidDataException )
        {
        }
    }

    // Provenance: the originating issue is unresolved; 8f214cf4 is the earliest commit found for these assertions.
    // The interface text is Serbian under a Serbian culture and neutral English under one without a catalog, and
    // every template of the application's catalog parses as a composite format. #649 with the owner direction of
    // 2026-12-15 under #644: the Current HTML caption is read from the catalog of the shared controls, which owns
    // it now; the translated and the fallback text it must show are unchanged. #521, owner decision of 2026-12-23: German
    // has a catalog now, so Icelandic stands for a culture without one; the fallback that is asserted is the same.
    [ AvaloniaFact( DisplayName = "UI resources translate Serbian, fall back to neutral English and keep every format template valid" ) ]
    public void UiResourcesTranslateSerbian()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CheckInterfaceText( "sr-Latn-RS", "Nijedan dokument nije izabran", "Trenutni HTML",
                "PDF · scan.pdf · Samo za čitanje · PDF strana 7 od 286 · Originalne boje skena" );
            foreach ( var culture in new[] { CultureInfo.CurrentUICulture, CultureInfo.GetCultureInfo( "is-IS" ) } )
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

            CheckInterfaceText( "is-IS", "No document selected", "Current HTML", "PDF · scan.pdf · Read-only · PDF page 7 of 286 · Original scan colors" );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        return;

        void CheckInterfaceText( string culture, string noDocument, string currentHtml, string pdfStatus )
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
            Assert.True( DocumentSurfacesText.NoDocumentSelected == noDocument && ControlsText.CurrentHtml == currentHtml );
            Assert.True( UiText.Format( UiText.PdfDocumentStatus, "scan.pdf", 7, 286, PdfEvidenceText.PdfOriginalColors ) == pdfStatus );
        }
    }

    [ AvaloniaFact( DisplayName = "Document status preserves every draft/read-only/invalid state and comparison explanation" ) ]
    public void DocumentStatusKeepsEveryState()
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
            Assert.True( DocumentEditState.Caption( readOnly, modified, invalid ) == expected );
        }
        var buffer = new SourceBuffer( BookSide.Revision, "chapter.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><body/></html>", false );
        buffer.Update( "<html" );
        var text = DocumentStatusText.Book( BookSide.Revision, buffer.Path, buffer, EditorView.Split, BookViewScope.CurrentHtml );
        Assert.True( text.StartsWith( "Revision · chapter.xhtml · Invalid draft · Split · Current HTML", StringComparison.Ordinal ) && text.EndsWith( buffer.Error!, StringComparison.Ordinal ) );
        Assert.Empty( DocumentStatusText.ComparisonHelp( WorkMode.Edit, true, false, EditorView.Code, buffer ) );
        Assert.Empty( DocumentStatusText.ComparisonHelp( WorkMode.Compare, true, true, EditorView.Design, buffer ) );
        Assert.True( DocumentStatusText.ComparisonHelp( WorkMode.Compare, true, false, EditorView.Code, buffer ) == UiText.CodeComparisonHelp );
        Assert.True( DocumentStatusText.ComparisonHelp( WorkMode.Compare, true, false, EditorView.Split, buffer ) == UiText.DraftComparisonHelp );
    }

    [ AvaloniaFact( DisplayName = "Source status identifies raw encoding, draft export encoding and analysis limits without changing bytes" ) ]
    public void SourceStatusIdentifiesRawEncoding()
    {
        var book = Sample( "revision.epub" );
        var bytes = Snapshot( book );
        var buffer = new SourceBuffer( BookSide.Revision, "book.xhtml", book.GetDocumentSource( "book.xhtml" ), false );
        var committed = DocumentStatusText.Source( book, buffer.Path, buffer, 4, 12, false, null );
        Assert.True( committed.Text == "XHTML · UTF-8 · Source 4:12" && committed.Detail == committed.Text );
        buffer.Update( "<html" );
        var draft = DocumentStatusText.Source( book, buffer.Path, buffer, 5, 3, true, "Analysis failed" );
        Assert.Equal( "XHTML · UTF-8 on Apply · Source 5:3 · folding/highlight region limit reached · folding/matching unavailable", draft.Text );
        Assert.True( draft.Detail.EndsWith( Environment.NewLine + "Analysis failed", StringComparison.Ordinal ) && Preserved( book, bytes ) );
    }

    /// <summary>
    /// Reads the option that a setting named <paramref name="name"/> binds to by reflection, independently of the binding
    /// generator under test (TD-52, #499), so a new setting of any option group is checked without being listed.
    /// </summary>
    [ UnconditionalSuppressMessage( "Trimming", "IL2075:DynamicallyAccessedMembers", Justification = "TD-75 (#621): the check discovers the " +
        "properties of every option group by reflection on purpose; the test executable is never trimmed." ) ]
    private static object? BoundOption( object options, string name ) => options.GetType().GetProperty( name )?.GetValue( options );
}
