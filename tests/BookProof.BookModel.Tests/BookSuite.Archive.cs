using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite
{
    // Part of the imported source f19c93bd "Import BookProof source from supplied archive" (no issue cited): an EPUB
    // entry whose path leaves the archive is refused when the book loads.
    [ Fact( DisplayName = "Archive traversal is rejected" ) ]
    public async Task ArchiveTraversal()
    {
        using var stream = new MemoryStream();
        await using ( var zip = new ZipArchive( stream, ZipArchiveMode.Create, true ) )
        {
            var entry = zip.CreateEntry( "../evil" );
            await using var s = await entry.OpenAsync( cancellationToken: TestContext.Current.CancellationToken );
            s.WriteByte( 1 );
        }

        try
        {
            await Book.LoadBytesAsync( "bad.epub", stream.ToArray(), ct: TestContext.Current.CancellationToken );
            Assert.Fail( "Accepted traversal" );
        }
        catch ( InvalidDataException )
        {
        }
    }
}
