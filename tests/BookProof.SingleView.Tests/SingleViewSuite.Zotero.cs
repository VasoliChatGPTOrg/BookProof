#if BOOKPROOF_WITHOUT_REFERENCES
using Avalonia.Automation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.Projection;
using Vipl.BookProof.Reading.Localization;
using Vipl.BookProof.Ribbon.Localization;
using Vipl.BookProof.Ribbon.Rendering;
#endif
using Vipl.BookProof.App;
using Vipl.BookProof.App.Localization;
using Vipl.BookProof.Core;
#if !BOOKPROOF_WITHOUT_REFERENCES
using Vipl.BookProof.References;
#endif
using Vipl.BookProof.Shell.Localization;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
#if BOOKPROOF_WITHOUT_REFERENCES
    // MOD-16 (#659): a smaller edition must preserve records, anchors and citation settings across save and reopen.
    internal void WithoutReferences() => TestReferenceEdition( studio =>
    {
        Assert.False( File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.References.dll" ) ), "The edition ships the References module" );
        Assert.False( HasCatalog( "ReferenceUiText", "BookProof.References" ), "The edition ships the omitted reference dialogs' resources" );
        // #647, #659 (020c6c0d, b5d99d11). Keep the shared tools visible even with both providers omitted.
        var page = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.References ) );
        var strip = ( RibbonStrip ) page.Content!;
        var groups = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
        Assert.True( groups.SequenceEqual( [ NavigationText.RibbonNotes, RibbonText.RibbonCitations, RibbonText.RibbonBibliography, ReadingText.RibbonNavigation,
            RibbonText.RibbonCaptionsAndIndex, RibbonText.RibbonZotero ] ), "Removing reference tools changed the shared ribbon" );
        Assert.True( studio.Commands.ContainsKey( "insert-footnote" ) && studio.Commands.ContainsKey( "add-citation" ) &&
            studio.Commands.ContainsKey( "zotero-web-connect" ), "The reduced edition lost shared command placements" );
        var project = studio.Session.Project;
        var history = studio.Session.HistoryCount;
        foreach ( var command in new[]
        {
            "import-references", "add-citation", "link-citation", "unlink-citations", "edit-citation", "citation-library",
            "citation-style", "insert-bibliography", "bibliography-settings", "refresh-citations", "reference-usage",
            "source-coordinates", "reference-locators", "compare-editions", "zotero-connect", "zotero-web-connect",
            "zotero-web-refresh", "zotero-web-disconnect"
        } )
        {
            Assert.True( studio.CommandUnavailable( command ) == UiText.ReferencesNotIncluded, "Missing edition reason for " + command );
            // #646 and #659: omitting the References provider must also disable each retained placement.
            if ( studio.Commands.TryGetValue( command, out var placements ) )
            {
                Assert.True( placements.All( control => !control.IsEnabled ), "An omitted feature left an enabled control for " + command );
            }
            var execution = studio.ExecuteAsync( command );
            Wait( () => execution );
            execution.GetAwaiter().GetResult();
        }
        Assert.True( studio.Session.HistoryCount == history, "A disabled command changed the project" );
        var roundTrip = ReopenProjectAsync( project );
        Wait( () => roundTrip );
        var reopened = roundTrip.GetAwaiter().GetResult();
        var anchor = new CitationAnchor( "book.xhtml", "ref1", "[1]" );
        Assert.Equal( CitationAnchorStatus.Resolved, CitationAnchors.Resolve( reopened.After!, anchor ).Status );
    } );

#else
    // MOD-16 (#659): omitting the external provider keeps saved Zotero snapshots and offline imports usable.
    internal void WithoutZotero() => TestReferenceEdition(
        studio =>
    {
        Assert.False( string.IsNullOrWhiteSpace( ReferenceUiText.ReferenceImportProject ), "The offline import dialog lost its translations" );
        foreach ( var id in new[]
        {
            "zotero-connect", "zotero-web-connect", "zotero-web-refresh", "zotero-web-disconnect", "citation-library"
        } )
        {
            Assert.True( studio.CommandUnavailable( id ) == UiText.ZoteroNotIncluded, "Missing provider reason for " + id );
            Assert.True( studio.Commands.TryGetValue( id, out var controls ) && controls.Count > 0 && controls.All( control => !control.IsEnabled ),
                "The References workspace offers an unavailable provider command: " + id );
        }

        var project = studio.Session.Project;
        var metadata = new BibliographicMetadata
        {
            Title = "Saved book"
        };
        var saved = new BibliographicItem( new( "zotero", "user:123", "BOOK0001" ), metadata, "7" );
        var library = project.Citations with
        {
            Items = project.Citations.Items.Add( saved )
        };
        var import = ReferenceImport.Parse( "offline.bib", "file", "@book{second, title={Offline book}}"u8.ToArray() );
        library = import.Preview( library ).Apply( library );
        studio.Session.ChangeCitations( project.Citations, library );
        var roundTrip = ReopenProjectAsync( project );
        Wait( () => roundTrip );
        var reopened = roundTrip.GetAwaiter().GetResult().Citations;
        Assert.True( reopened.HasSameContent( project.Citations ), "The offline library changed after reopening" );
        Assert.True( reopened.Items.Contains( saved ), "The saved Zotero record was lost" );
        Assert.True( reopened.Items.Any( item => item.Metadata.Title == "Offline book" ), "The offline import was lost" );
    } );
#endif

    // #659: an omitted feature must leave neither a host copy of its catalog nor any package satellites.
    private static bool HasCatalog( string name, string assembly ) =>
        typeof( StudioWindow ).Assembly.GetManifestResourceNames().Any( path => path.EndsWith( $".{name}.resources", StringComparison.Ordinal ) ) ||
        Directory.EnumerateFiles( AppContext.BaseDirectory, assembly + ".resources.dll", SearchOption.AllDirectories ).Any();

    private static void TestReferenceEdition( Action<StudioWindow> verify )
    {
        Assert.False( File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Zotero.dll" ) ), "The edition ships the Zotero provider" );
        Assert.False( HasCatalog( "ZoteroUiText", "BookProof.Zotero" ), "The edition ships the omitted provider's resources" );
        var ( view, _, studio ) = Open( 1080, 720 );
        try
        {
            var workspace = studio.ExecuteAsync( "workspace-references" );
            Wait( () => workspace );
            workspace.GetAwaiter().GetResult();
            Settle( view );

            // #467. The workspace opens with its own panes. An edition leaves out the pane of a module that it does not have.
            Assert.Equal( UiText.Format( ShellText.WorkspaceOpened, UiText.WorkspaceReferencesTitle ), studio.GlobalStatus.Text );
            verify( studio );
        }
        finally
        {
            view.Close();
        }
    }

    private static async Task<ReviewProject> ReopenProjectAsync( ReviewProject project )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await project.SaveAsync( path );
            return await ReviewProject.LoadAsync( path );
        }
        finally
        {
            File.Delete( path );
        }
    }
}
