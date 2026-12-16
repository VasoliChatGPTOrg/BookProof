using System.Text;
using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.BookCoverChecks cases and assertions with their owner.
internal sealed partial class RichContentSuite
{
    private async Task BookCoverChecks()
    {
        await Test( "Book cover names one image with cover-image, keeps a shared image and its references, moves the property on replacement and refuses other media types",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation );
                book.Resources[ "shared.png" ] = [ .. Convert.FromBase64String( ImagePng ) ];
                await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1>A</h1><img src='shared.png' alt='Shared'/></body></html>" );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var chapter = book.GetDocumentSource( "a.xhtml" );
                var package = book.Resources[ book.PackagePath! ].ToArray();
                Check( BookCover.Read( book ) is { Path: null } state && state.Candidates.Contains( "shared.png" ), "The shared image was not offered as a cover" );

                await session.SetCoverAsync( "shared.png", null );
                var revision = session.Project.After!;
                Check( BookCover.Read( revision ).Path == "shared.png" && revision.GetDocumentSource( "a.xhtml" ) == chapter
                                                                       && revision.Resources[ "shared.png" ].SequenceEqual( Convert.FromBase64String( ImagePng ) ), "Choosing the shared image changed its bytes or references" );

                await session.SetCoverAsync( null, ImageAsset.Create( "cover.png", Convert.FromBase64String( ImagePng ) ) );
                revision = session.Project.After!;
                var opf = Encoding.UTF8.GetString( [ .. revision.Resources[ revision.PackagePath! ] ] );
                Check( BookCover.Read( revision ).Path is { } cover && cover != "shared.png" && revision.Resources.ContainsKey( "shared.png" )
                       && opf.Split( BookCover.CoverProperty ).Length == 2,
                    "Replacing the cover did not move the single cover-image property: " + opf );

                var refused = false;
                try
                {
                    await session.SetCoverAsync( "nav.xhtml", null );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused && BookCover.Read( session.Project.After! ).Path == BookCover.Read( revision ).Path, "A document was accepted as the cover" );
                await session.UndoAsync();
                await session.UndoAsync();
                Check( session.Project.After!.Resources[ book.PackagePath! ].SequenceEqual( package ), "Undo did not restore the package" );
            } );
    }
}
