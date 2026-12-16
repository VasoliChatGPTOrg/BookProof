#if BOOKPROOF_WITHOUT_REFERENCES
using Avalonia.Automation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.Reading.Localization;
using Vipl.BookProof.Ribbon.Rendering;
#endif
using Vipl.BookProof.App;
using Vipl.BookProof.App.Localization;
using Vipl.BookProof.Core;
#if !BOOKPROOF_WITHOUT_REFERENCES
using Vipl.BookProof.References;
#endif

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
#if BOOKPROOF_WITHOUT_REFERENCES
    // MOD-16 (#659): a smaller edition must preserve records, anchors and citation settings across save and reopen.
    internal int RunWithoutReferences() => TestReferenceEdition( "An edition without reference tools keeps existing project citations", studio =>
    {
        Check( !File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.References.dll" ) ), "The edition ships the References module" );
        Check( !HasCatalog( "ReferenceUiText", "BookProof.References" ), "The edition ships the omitted reference dialogs' resources" );
        // #647, #659 (020c6c0d, b5d99d11). Keep the shared tools visible even with both providers omitted.
        var page = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.References ) );
        var strip = ( RibbonStrip ) page.Content!;
        var groups = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
        Check( groups.SequenceEqual( [ NavigationText.RibbonNotes, UiText.RibbonCitations, UiText.RibbonBibliography, ReadingText.RibbonNavigation,
            UiText.RibbonCaptionsAndIndex, UiText.RibbonZotero ] ), "Removing reference tools changed the shared ribbon" );
        Check( studio.Commands.ContainsKey( "insert-footnote" ) && studio.Commands.ContainsKey( "add-citation" ) &&
            studio.Commands.ContainsKey( "zotero-web-connect" ), "The reduced edition lost shared command placements" );
        var project = studio.Session.Project;
        var item = new BibliographicItem( new( "zotero", "user:123", "BOOK0001" ), new() { Title = "Saved book" }, "7" );
        var anchor = new CitationAnchor( "book.xhtml", "ref1", "[1]" );
        var library = project.Citations with
        {
            Style = "chicago-author-date",
            StyleLocale = "sr-Cyrl",
            Items = [ item ],
            Occurrences = [ new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, [ new( item.Key, "page", "17" ) ] ) ]
        };
        studio.Session.ChangeCitations( project.Citations, library );
        // #659/#606–#609: omitting capture, navigation and edition comparison must keep their persisted data.
        var coordinates = SavedCoordinates( anchor );
        studio.Session.ChangeReferences( project.References, coordinates );
        var history = studio.Session.HistoryCount;
        foreach ( var command in new[]
        {
            "import-references", "add-citation", "link-citation", "unlink-citations", "edit-citation", "citation-library",
            "citation-style", "insert-bibliography", "bibliography-settings", "refresh-citations", "reference-usage",
            "source-coordinates", "reference-locators", "compare-editions", "zotero-connect", "zotero-web-connect",
            "zotero-web-refresh", "zotero-web-disconnect"
        } )
        {
            Check( studio.CommandUnavailable( command ) == UiText.ReferencesNotIncluded, "Missing edition reason for " + command );
            // #646 and #659: omitting the References provider must also disable each retained placement.
            if ( studio.Commands.TryGetValue( command, out var placements ) )
            {
                Check( placements.All( control => !control.IsEnabled ), "An omitted feature left an enabled control for " + command );
            }
            var execution = studio.ExecuteAsync( command );
            Wait( () => execution );
            execution.GetAwaiter().GetResult();
        }
        Check( studio.Session.HistoryCount == history && project.Citations == library, "A disabled command changed the project" );
        Check( project.References == coordinates, "A disabled command modified the reference coordinates" );
        var roundTrip = ReopenProjectAsync( project );
        Wait( () => roundTrip );
        var reopened = roundTrip.GetAwaiter().GetResult();
        Check( reopened.Citations == library, "The project lost its citation data" );
        Check( reopened.References == coordinates, "The project lost coordinates, evidence or edition correspondences" );
        Check( CitationAnchors.Resolve( reopened.After!, reopened.Citations.Occurrences.Single().Anchor ).Status == CitationAnchorStatus.Resolved,
            "The saved citation no longer identifies its reference in the revision" );
    } );

    private static ReferenceSystemLibrary SavedCoordinates( CitationAnchor anchor )
    {
        ReferenceLabel page = new( [ "17" ] );
        ReferenceProvenance evidence = new( ReferenceCertainty.Verified ) { Evidence = "A17" };
        return new()
        {
            Works = [ new( "work", "Saved book" ) ],
            Schemes =
            [
                new( "first", 1, "First", "work", [ new( "page", ReferenceLevelKind.Number, "A" ) ] ),
                new( "second", 1, "Second", "work", [ new( "page", ReferenceLevelKind.Number, "B" ) ] )
            ],
            Coordinates = [ new( Guid.NewGuid(), "first", page, anchor ) { Provenance = evidence } ],
            Correspondences = [ new( Guid.NewGuid(), new( "first", page ), new( "second", new( [ "24" ] ) ), evidence ) ]
        };
    }
#else
    // MOD-16 (#659): omitting the external provider keeps saved Zotero snapshots and offline imports usable.
    internal int RunWithoutZotero() => TestReferenceEdition( "An edition without Zotero keeps offline citations and explains unavailable provider commands",
        studio =>
    {
        Check( !string.IsNullOrWhiteSpace( ReferenceUiText.ReferenceImportProject ), "The offline import dialog lost its translations" );
        foreach ( var id in new[]
        {
            "zotero-connect", "zotero-web-connect", "zotero-web-refresh", "zotero-web-disconnect", "citation-library"
        } )
        {
            Check( studio.CommandUnavailable( id ) == UiText.ZoteroNotIncluded, "Missing provider reason for " + id );
            Check( studio.Commands.TryGetValue( id, out var controls ) && controls.Count > 0 && controls.All( control => !control.IsEnabled ),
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
        Check( reopened.HasSameContent( project.Citations ), "The offline library changed after reopening" );
        Check( reopened.Items.Contains( saved ), "The saved Zotero record was lost" );
        Check( reopened.Items.Any( item => item.Metadata.Title == "Offline book" ), "The offline import was lost" );
    } );
#endif

    // #659: an omitted feature must leave neither a host copy of its catalog nor any package satellites.
    private static bool HasCatalog( string name, string assembly ) =>
        typeof( StudioWindow ).Assembly.GetManifestResourceNames().Any( path => path.EndsWith( $".{name}.resources", StringComparison.Ordinal ) ) ||
        Directory.EnumerateFiles( AppContext.BaseDirectory, assembly + ".resources.dll", SearchOption.AllDirectories ).Any();

    private int TestReferenceEdition( string name, Action<StudioWindow> verify )
    {
        Test( name,
            () =>
        {
            Check( !File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Zotero.dll" ) ), "The edition ships the Zotero provider" );
            Check( !HasCatalog( "ZoteroUiText", "BookProof.Zotero" ), "The edition ships the omitted provider's resources" );
            var ( view, _, studio ) = Open( 1080, 720 );
            try
            {
                var workspace = studio.ExecuteAsync( "workspace-references" );
                Wait( () => workspace );
                workspace.GetAwaiter().GetResult();
                Settle( view );
                verify( studio );
            }
            finally
            {
                view.Close();
            }
        } );
        return _failed == 0 ? 0 : 1;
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
