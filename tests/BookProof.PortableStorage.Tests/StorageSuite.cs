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
    [ Theory( DisplayName = "Content that is as long as its container declares is read whole" ) ]
    [ InlineData( 0 ) ]
    [ InlineData( 4 ) ]
    public async Task DeclaredLength( int length )
    {
        var content = Enumerable.Range( 1, length ).Select( value => ( byte ) value ).ToArray();
        Assert.Equal( content, await DeclaredContent.ReadAsync( new MemoryStream( content ), length, "a.css", TestContext.Current.CancellationToken ) );
    }

    [ Theory( DisplayName = "Content that is longer or shorter than its container declares is refused by name and not read past its declared end" ) ]
    [ InlineData( 1, 0 ) ]
    [ InlineData( 5, 4 ) ]
    [ InlineData( 3, 4 ) ]
    public async Task OtherLength( int length, int declared )
    {
        using var stream = new MemoryStream( new byte[ length ] );
        var refusal = await Assert.ThrowsAsync<InvalidDataException>( () => DeclaredContent.ReadAsync( stream, declared, "a.css", TestContext.Current.CancellationToken ) );
        Assert.Equal( ErrorText.Format( StorageErrors.ArchiveEntryLengthDiffers, "a.css" ), refusal.Message );
        Assert.True( stream.Position <= declared + 1 );
    }
}
