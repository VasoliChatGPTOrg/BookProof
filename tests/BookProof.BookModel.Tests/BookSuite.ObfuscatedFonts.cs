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

    // Issue #705, first and second criterion ("every obfuscated font opens with the method and the key that the saved container states", "A
    // font by Adobe's method, which needs a UUID, stays readable when the new identifier is not one"). The package is written by its editors
    // and as source, so both ways are checked. The expected keys were computed with sha1sum.
    [ Theory( DisplayName = "A changed identifier obfuscates the fonts of the book again with its key, and by the method of the specification where Adobe's has none" ) ]
    [ InlineData( EpubObfuscation, SampleIdentifier, SampleIdentifierKey, BookNumber, EpubObfuscation, BookNumberKey, 1040 ) ]
    [ InlineData( AdobeObfuscation, FirstUuid, "1234567890abcdef1234567890abcdef", OtherUuid, AdobeObfuscation, "0fedcba987654321fedcba9876543210", 1024 ) ]
    [ InlineData( AdobeObfuscation, FirstUuid, "1234567890abcdef1234567890abcdef", BookNumber, EpubObfuscation, BookNumberKey, 1040 ) ]
    [ InlineData( EpubObfuscation, FirstUuid, "cde192f2f359e586a968c4bd23f5ba97482edfac", OtherUuid, EpubObfuscation, "cc07737b73c4d90fda356ac5e620a1a5826e96e8", 1040 ) ]
    public async Task FontsFollowTheIdentifier( string method, string identifier, string key, string changed, string changedMethod, string changedKey, int changedLength )
    {
        var token = TestContext.Current.CancellationToken;
        var font = SampleFont( 4000 );
        var expected = Obfuscated( font, changedKey, changedLength );
        var written = await BookWithFont();
        PackageDocument.Write( written, XDocument.Parse( ObfuscatedPackage( changed ), LoadOptions.PreserveWhitespace ) );
        var applied = await ( await BookWithFont() ).ApplyTextSourcesAsync( [ new( "book.opf", ObfuscatedPackage( changed ) ) ], token );
        foreach ( var book in new[] { written, applied } )
        {
            Assert.Equal( expected, book.Resources[ ObfuscatedFontPath ] );
            Assert.True( XNode.DeepEquals( XDocument.Parse( EncryptionFile( changedMethod, "EPUB/fonts/my%20face.ttf" ) ), Book.ReadXml( book.Resources[ "META-INF/encryption.xml" ] ) ) );
        }

        return;

        async Task<Book> BookWithFont()
        {
            var book = await PackagedBook( ObfuscatedPackage( identifier ), EncryptionFile( method, "EPUB/fonts/my%20face.ttf" ) );
            book.Resources[ ObfuscatedFontPath ] = Obfuscated( font, key, method == EpubObfuscation ? 1040 : 1024 );
            return book;
        }

        static string ObfuscatedPackage( string identifier ) => SamplePackage.Replace( SampleIdentifier, identifier, StringComparison.Ordinal );
    }

    // Issue #705, fifth criterion ("Books without encryption.xml, and fonts that could not be opened before the edit, keep their bytes"), and
    // the unrelated edits that AGENTS.md preserves. A package without an identifier gives no key, so its font waits in plain bytes for the next.
    [ Fact( DisplayName = "A font keeps its bytes when no identifier changed or it did not open before, and survives a package that loses its identifier for a while" ) ]
    public async Task FontsWithoutANewKeyStay()
    {
        var token = TestContext.Current.CancellationToken;
        var font = SampleFont( 4000 );
        var obfuscated = Obfuscated( font, SampleIdentifierKey, 1040 );
        var encryption = EncryptionFile( EpubObfuscation, "EPUB/fonts/my%20face.ttf", "EPUB/fonts/gone.ttf" );
        var titled = SamplePackage.Replace( "A small editorial test", "Another title", StringComparison.Ordinal );
        var numbered = SamplePackage.Replace( SampleIdentifier, BookNumber, StringComparison.Ordinal );
        ( string? Encryption, ImmutableArray<byte> Stored, string Package )[] kept = [ ( encryption, obfuscated, titled ),
            ( encryption, Obfuscated( font, BookNumberKey, 1040 ), SamplePackage.Replace( SampleIdentifier, OtherUuid, StringComparison.Ordinal ) ),
            ( null, obfuscated, numbered ),
            ( EncryptionFile( "http://www.w3.org/2001/04/xmlenc#aes128-cbc", "EPUB/fonts/my%20face.ttf" ), font, numbered ) ];
        foreach ( var ( file, stored, package ) in kept )
        {
            var book = await Edited( file, stored, package );
            Assert.Equal( stored, book.Resources[ ObfuscatedFontPath ] );
            Assert.Equal( file, book.Resources.TryGetValue( "META-INF/encryption.xml", out var bytes ) ? Book.Decode( bytes ) : null );
        }

        var start = SamplePackage.IndexOf( "<dc:identifier", StringComparison.Ordinal );
        var end = SamplePackage.IndexOf( "</dc:identifier>", StringComparison.Ordinal ) + "</dc:identifier>".Length;
        var unidentified = await Edited( encryption, obfuscated, SamplePackage.Remove( start, end - start ) );
        Assert.Equal( font, unidentified.Resources[ ObfuscatedFontPath ] );
        var identified = await unidentified.ApplyTextSourcesAsync( [ new( "book.opf", numbered ) ], token );
        Assert.Equal( Obfuscated( font, BookNumberKey, 1040 ), identified.Resources[ ObfuscatedFontPath ] );
        return;

        async Task<Book> Edited( string? file, ImmutableArray<byte> stored, string package )
        {
            var book = await PackagedBook( SamplePackage, file );
            book.Resources[ ObfuscatedFontPath ] = stored;
            return await book.ApplyTextSourcesAsync( [ new( "book.opf", package ) ], token );
        }
    }

    private const string SampleIdentifier = "urn:bookproof:sample", SampleIdentifierKey = "cafa0d697f41a1ac114569e04cdd5c8ca5c11c63";
    private const string FirstUuid = "urn:uuid:12345678-90ab-cdef-1234-567890abcdef", OtherUuid = "urn:uuid:0fedcba9-8765-4321-fedc-ba9876543210";
    private const string SamplePackage = """
        <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="id"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>A small editorial test</dc:title><dc:identifier id="id">urn:bookproof:sample</dc:identifier><dc:language>en</dc:language><meta property="dcterms:modified">2026-11-13T00:00:00Z</meta></metadata><manifest><item id="main" href="book.xhtml" media-type="application/xhtml+xml"/><item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/></manifest><spine><itemref idref="main"/></spine></package>
        """;

    /// <summary>The sample book with this package and encryption file.</summary>
    private static async Task<Book> PackagedBook( string package, string? encryption )
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        PackageDocument.Write( book, XDocument.Parse( package, LoadOptions.PreserveWhitespace ) );
        foreach ( var ( path, bytes ) in Container( encryption ) )
        {
            book.Resources[ path ] = bytes;
        }

        return book;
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
