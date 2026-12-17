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
}
