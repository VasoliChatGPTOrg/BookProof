using Vipl.BookProof.App.Localization;
using Vipl.BookProof.Core;
using Vipl.BookProof.References;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    // MOD-16 (#659): omitting the external provider keeps saved Zotero snapshots and offline imports usable.
    internal int RunWithoutZotero()
    {
        Test( "An edition without Zotero keeps offline citations and explains unavailable provider commands",
            () =>
        {
            Check( !File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Zotero.dll" ) ), "The edition ships the Zotero provider" );
            var ( view, _, studio ) = Open( 1080, 720 );
            try
            {
                var workspace = studio.ExecuteAsync( "workspace-references" );
                Wait( () => workspace );
                workspace.GetAwaiter().GetResult();
                Settle( view );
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
                var roundTrip = CheckStoredLibraryAsync( project, saved );
                Wait( () => roundTrip );
                roundTrip.GetAwaiter().GetResult();
            }
            finally
            {
                view.Close();
            }
        } );
        return _failed == 0 ? 0 : 1;
    }

    private static async Task CheckStoredLibraryAsync( ReviewProject project, BibliographicItem saved )
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ReviewProject.FileExtension );
        try
        {
            await project.SaveAsync( path );
            var reopened = await ReviewProject.LoadAsync( path );
            Check( reopened.Citations.HasSameContent( project.Citations ), "The offline library changed after reopening" );
            Check( reopened.Citations.Items.Contains( saved ), "The saved Zotero record was lost" );
            Check( reopened.Citations.Items.Any( item => item.Metadata.Title == "Offline book" ), "The offline import was lost" );
        }
        finally
        {
            File.Delete( path );
        }
    }
}
