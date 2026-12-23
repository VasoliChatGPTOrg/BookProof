using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PortableStorage.Localization;
using Xunit;

namespace Vipl.BookProof.PortableStorage.Tests;

public sealed class StorageSuite
{
    // #643. Storage must resolve its own localized failure even when no application module is loaded.
    [ Theory ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void ExportPathError( string language )
    {
        const string key = nameof( StorageErrors.CannotResolveTheExportPath );
        var translated = ErrorText.Lookup( StorageErrors.Resources, key, CultureInfo.GetCultureInfo( language ) );
        Assert.NotEqual( ErrorText.Lookup( StorageErrors.Resources, key, CultureInfo.InvariantCulture ), translated );
        Assert.Contains( "book.epub", ErrorText.Format( translated, "book.epub" ), StringComparison.Ordinal );
    }

    // #513. The size limits of f19c93bd are checked against the length that an archive declares. They hold only if exactly that many bytes are read.
    [ Theory( DisplayName = "Content is read only when it is as long as its container declares" ) ]
    [ InlineData( 4, 4, true ) ]
    [ InlineData( 0, 0, true ) ]
    [ InlineData( 5, 4, false ) ]
    [ InlineData( 3, 4, false ) ]
    [ InlineData( 1, 0, false ) ]
    public async Task DeclaredLength( int real, int declared, bool accepted )
    {
        var token = TestContext.Current.CancellationToken;
        byte[] content = [ .. Enumerable.Range( 1, real ).Select( value => ( byte ) value ) ];
        using var stream = new MemoryStream( content );
        var reading = DeclaredContent.ReadAsync( stream, declared, "a.css", token );
        if ( accepted )
        {
            Assert.Equal( content, await reading );
            return;
        }

        Assert.Equal( ErrorText.Format( StorageErrors.ArchiveEntryLengthDiffers, "a.css" ), ( await Assert.ThrowsAsync<InvalidDataException>( () => reading ) ).Message );
        Assert.True( stream.Position <= declared + 1, "The content was read past its declared end" );
    }
}
