using System.Collections.Immutable;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

// Issue #688 ("Test font licensing/subsetting/embedding"): a book may ship its fonts obfuscated, and what draws with them has to open
// them first. EPUB 3.3, section 4.4: the first 1040 bytes of the file are combined with the SHA-1 of the package's unique identifier,
// whose spaces, tabs and line breaks are left out; section 4.2.6.3.2 names the files. Adobe's tools combine 1024 bytes with the 16
// bytes of the UUID that identifies the package, as the published sources of Readium and foliate-js read them. The SHA-1 keys below
// were computed with sha1sum, not with the code under test.
public sealed partial class BookSuite
{
    private const string EpubObfuscation = "http://www.idpf.org/2008/embedding", AdobeObfuscation = "http://ns.adobe.com/pdf/enc#RC";
    private const string BookNumber = "urn:isbn:9788675601586", BookNumberKey = "fd99bb2f10e47349db0213141533aa9f5a2930eb";
    private const string ObfuscatedFontPath = "EPUB/fonts/my face.ttf";

    [ Theory( DisplayName = "An obfuscated font opens with the key its method takes from the identifiers of the package, whatever its length" ) ]
    [ InlineData( EpubObfuscation, BookNumber, BookNumberKey, 1040 ) ]
    [ InlineData( EpubObfuscation, "\n  urn:isbn:978 86 7560\t158 6\r\n", BookNumberKey, 1040 ) ]
    [ InlineData( EpubObfuscation, "urn:uuid:12345678-90ab-cdef-1234-567890abcdef", "cde192f2f359e586a968c4bd23f5ba97482edfac", 1040 ) ]
    [ InlineData( AdobeObfuscation, "urn:uuid:12345678-90AB-CDEF-1234-567890ABCDEF", "1234567890abcdef1234567890abcdef", 1024 ) ]
    [ InlineData( AdobeObfuscation, " 12345678-90ab-cdef-1234-567890abcdef ", "1234567890abcdef1234567890abcdef", 1024 ) ]
    public void ObfuscatedFontsOpen( string method, string identifier, string key, int obfuscatedLength )
    {
        foreach ( var length in new[] { 64, obfuscatedLength, 4000 } )
        {
            var font = SampleFont( length );
            var obfuscated = Obfuscated( font, key, obfuscatedLength );
            var fonts = ObfuscatedFonts.Of( Container( EncryptionFile( method, "EPUB/fonts/my%20face.ttf" ) ), Identified( "another identifier", identifier ) );

            Assert.Equal( font, fonts.Readable( ObfuscatedFontPath, obfuscated ) );
            Assert.Equal( obfuscated, fonts.Readable( "EPUB/fonts/other.ttf", obfuscated ) );

            // Some tools list a font that they then ship as it is.
            Assert.Equal( font, fonts.Readable( ObfuscatedFontPath, font ) );
        }
    }

    [ Fact( DisplayName = "A font stays as the book holds it when no identifier opens it, its method is unknown or the encryption file cannot be read, and one bad entry spares the others" ) ]
    public void UnopenedFontsStay()
    {
        var obfuscated = Obfuscated( SampleFont( 4000 ), BookNumberKey, 1040 );
        var named = EncryptionFile( EpubObfuscation, "EPUB/fonts/my%20face.ttf" );
        ( string? Encryption, string Identifier )[] unopened = [ ( named, "urn:isbn:9788675601587" ),
            ( EncryptionFile( AdobeObfuscation, "EPUB/fonts/my%20face.ttf" ), BookNumber ),
            ( EncryptionFile( "http://www.w3.org/2001/04/xmlenc#aes128-cbc", "EPUB/fonts/my%20face.ttf" ), BookNumber ),
            ( named[ .. ^ 20 ], BookNumber ),
            ( "", BookNumber ),
            ( null, BookNumber ) ];
        foreach ( var ( encryption, identifier ) in unopened )
        {
            Assert.Equal( obfuscated, ObfuscatedFonts.Of( Container( encryption ), Identified( identifier ) ).Readable( ObfuscatedFontPath, obfuscated ) );
        }

        var spared = EncryptionFile( EpubObfuscation, "../outside.ttf", "", "/EPUB/fonts/my%20face.ttf" );
        Assert.Equal( SampleFont( 4000 ), ObfuscatedFonts.Of( Container( spared ), Identified( BookNumber ) ).Readable( ObfuscatedFontPath, obfuscated ) );
    }

    /// <summary>Bytes that start as a TrueType file does.</summary>
    private static ImmutableArray<byte> SampleFont( int length ) => [ 0, 1, 0, 0, .. Enumerable.Range( 4, length - 4 ).Select( index => ( byte ) ( index * 7 ) ) ];

    private static ImmutableArray<byte> Obfuscated( ImmutableArray<byte> font, string key, int length )
    {
        var mask = Convert.FromHexString( key );
        return [ .. font.Select( ( value, index ) => index < length ? ( byte ) ( value ^ mask[ index % mask.Length ] ) : value ) ];
    }

    private static string EncryptionFile( string method, params string[] references ) => """<encryption xmlns="urn:oasis:names:tc:opendocument:xmlns:container" xmlns:enc="http://www.w3.org/2001/04/xmlenc#">"""
        + string.Concat( references.Select( reference => $"""<enc:EncryptedData><enc:EncryptionMethod Algorithm="{method}"/><enc:CipherData><enc:CipherReference URI="{reference}"/></enc:CipherData></enc:EncryptedData>""" ) )
        + "</encryption>";

    private static Dictionary<string, ImmutableArray<byte>> Container( string? encryption ) => encryption is null ? [] : new()
    {
        [ "META-INF/encryption.xml" ] = [ .. Encoding.UTF8.GetBytes( encryption ) ]
    };

    private static ImmutableArray<MetadataItem> Identified( params string[] identifiers ) => [ new( "title", BookNumber, "" ), .. identifiers.Select( identifier => new MetadataItem( "identifier", identifier, "" ) ) ];
}
