using System.Globalization;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite
{
    private static byte[] DeclaredXhtml( string encoding, byte[] text ) =>
    [
        .. Encoding.ASCII.GetBytes( $"<?xml version=\"1.0\" encoding=\"{encoding}\"?><html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>" ),
        .. text,
        .. Encoding.ASCII.GetBytes( "</p></body></html>" )
    ];

    // #451 (encoding at import with valid and malformed encodings), transferred to #690; the refusal is in Book.cs
    // ResolveDeclaredEncoding and had no test. A source decodes in the legacy encoding it declares. An encoding .NET does
    // not know is a localized refusal that names it, never an unlocalized framework error or a guess at another encoding,
    // and bytes the declared encoding cannot hold are refused rather than replaced.
    [ Fact( DisplayName = "Import decodes a declared legacy encoding and refuses an unknown encoding or undecodable bytes with a localized message" ) ]
    public void DeclaredEncodingAtImport()
    {
        Assert.Contains( "<p>\u0161\u0111\u010D\u0107\u017E</p>", Book.Decode( DeclaredXhtml( "windows-1250", [ 0x9A, 0xF0, 0xE8, 0xE6, 0x9E ] ) ), StringComparison.Ordinal );
        Assert.Equal( "windows-1250", Book.SourceEncodingName( DeclaredXhtml( "windows-1250", [ 0x9A ] ) ) );

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach ( var culture in new[] { "en-US", "sr-Latn-RS", "sr-Cyrl-RS" } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( culture );
                var unknown = Assert.Throws<InvalidDataException>( () => Book.Decode( DeclaredXhtml( "x-bookproof-unknown", "a"u8.ToArray() ) ) );
                Assert.Equal( ErrorText.Format( BookModelErrors.UnknownDeclaredEncoding, "x-bookproof-unknown" ), unknown.Message );
                Assert.IsType<ArgumentException>( unknown.InnerException, exactMatch: false );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        Assert.Throws<DecoderFallbackException>( () => Book.Decode( DeclaredXhtml( "utf-8", [ 0xC3, 0x28 ] ) ) );
    }
}
