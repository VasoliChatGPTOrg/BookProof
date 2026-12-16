using System.Text;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.EpubStructure.Tests;

// #650 and #667. Preserve the original CoreSuite.ManifestChecks cases and assertions with their owner.
internal sealed partial class EpubStructureSuite
{
    private async Task ManifestChecks()
    {
        await Test( "Manifest edits rename an ID with its spine reference, refuse duplicate IDs and misplaced navigation properties and undo as one step",
            async () =>
            {
                var ( book, session ) = await ContentsSession();
                var form = PackageManifest.Read( book );
                var package = book.Resources[ book.PackagePath! ].ToArray();
                Check( form.Items.Select( item => item.Id ).SequenceEqual( [ "a", "b", "extra", "nav" ] ) && form.Items[ 3 ] is { Properties: "nav", Path: "nav.xhtml", MediaType: "application/xhtml+xml" },
                    "The manifest was not read as it is" );

                Check( Problems( 1, form.Items[ 1 ] with
                {
                    Id = "a"
                } ) == 2, "A duplicate ID was accepted" );
                Check( Problems( 0, form.Items[ 0 ] with
                {
                    Id = "1bad"
                } ) == 1, "An invalid ID was accepted" );
                Check( Problems( 0, form.Items[ 0 ] with
                {
                    Properties = "nav"
                } ) == 2, "A second navigation item was accepted" );
                Check( Problems( 3, form.Items[ 3 ] with
                {
                    MediaType = "text/plain"
                } ) == 1, "A non-XHTML navigation item was accepted" );

                var refused = false;
                try
                {
                    await session.EditManifestAsync( form, With( 1, form.Items[ 1 ] with
                    {
                        Id = "a"
                    } ) );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused && session.Project.After!.Resources[ book.PackagePath! ].SequenceEqual( package ), "The duplicate ID was written" );
                await session.EditManifestAsync( form, With( 0, form.Items[ 0 ] with
                {
                    Id = "chapter-a"
                } ) );
                var opf = Encoding.UTF8.GetString( [ .. session.Project.After!.Resources[ book.PackagePath! ] ] );
                Check( opf.Contains( "id=\"chapter-a\"" ) && opf.Contains( "idref=\"chapter-a\"" ) && !opf.Contains( "idref=\"a\"" ) && session.Project.After!.Documents[ 0 ].Path == "a.xhtml",
                    "The renamed ID was not replaced in the spine: " + opf );
                await session.UndoAsync();
                Check( session.Project.After!.Resources[ book.PackagePath! ].SequenceEqual( package ), "Undo did not restore the package" );
                return;

                ManifestItem[] With( int index, ManifestItem item ) => [ .. form.Items.Select( ( entry, position ) => position == index ? item : entry ) ];

                int Problems( int index, ManifestItem item ) => PackageManifest.Rows( With( index, item ) ).Count( row => row.Problem is not null );
            } );
    }
}
