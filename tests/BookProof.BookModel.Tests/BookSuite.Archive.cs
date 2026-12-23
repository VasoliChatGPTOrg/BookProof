using System.IO.Compression;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Core.Localization;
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

    private const uint Mebibyte = 1024 * 1024;

    private static async Task<string> RefusedAsync( byte[] archive ) => ( await Assert.ThrowsAsync<InvalidDataException>( () =>
        Book.LoadBytesAsync( "book.epub", archive, ct: TestContext.Current.CancellationToken ) ) ).Message;

    // Limits of the imported source f19c93bd (no issue cited), checked for #513: at most 64 MiB in an entry and no entry twice.
    [ Fact( DisplayName = "An EPUB with an entry over 64 MiB or with a repeated entry is refused with its reason" ) ]
    public async Task EntryLimits()
    {
        Assert.Equal( BookModelErrors.EPUBExceedsTheDecompressedSizeLimit, await RefusedAsync( await ArchiveAsync( ( "large.bin", [ 1 ], 64 * Mebibyte + 1 ) ) ) );
        Assert.NotEqual( BookModelErrors.EPUBExceedsTheDecompressedSizeLimit, await RefusedAsync( await ArchiveAsync( ( "large.bin", [ 1 ], 64 * Mebibyte ) ) ) );
        Assert.Equal( ErrorText.Format( BookModelErrors.DuplicateEPUBResource, "a.css" ), await RefusedAsync( await ArchiveAsync( ( "a.css", [ 1 ], null ), ( "a.css", [ 2 ], null ) ) ) );
    }

    // The total of 512 MiB comes from f19c93bd as well (no issue cited). The entries before the last one are read, so their content is real.
    [ Fact( DisplayName = "An EPUB whose entries exceed 512 MiB together is refused with its reason" ) ]
    public async Task TotalLimit()
    {
        var zeros = new byte[ 64 * Mebibyte ];
        ( string Name, byte[] Content, uint? Declared )[] entries = [ .. Enumerable.Range( 0, 8 ).Select( index => ( $"{index}.bin", zeros, ( uint? ) null ) ),
            ( "last.bin", [ 1 ], null ) ];
        Assert.Equal( BookModelErrors.EPUBExceedsTheDecompressedSizeLimit, await RefusedAsync( await ArchiveAsync( entries ) ) );
    }

    // The input limit of f19c93bd (no issue cited). It is checked before the file is read, so a sparse file is enough.
    [ Fact( DisplayName = "A file over 512 MiB is refused before it is read" ) ]
    public async Task FileLimit()
    {
        var path = Path.GetTempFileName();
        try
        {
            await using ( var file = File.OpenWrite( path ) )
            {
                file.SetLength( 512 * Mebibyte + 1 );
            }

            var refusal = await Assert.ThrowsAsync<InvalidDataException>( () => Book.LoadAsync( path, TestContext.Current.CancellationToken ) );
            Assert.Equal( BookModelErrors.FileExceedsThe512MiBInputLimit, refusal.Message );
        }
        finally
        {
            File.Delete( path );
        }
    }

    // #513. The limits read the length that the archive declares, so an entry must not deliver more.
    [ Fact( DisplayName = "An EPUB entry that is longer than it declares is refused" ) ]
    public async Task UnderstatedEntry() => Assert.NotEmpty( await RefusedAsync( await ArchiveAsync( ( "a.bin", new byte[ Mebibyte ], 10 ) ) ) );
}
