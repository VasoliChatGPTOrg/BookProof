using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// The fonts an EPUB ships obfuscated, so that a font copied out of the container does not work by itself (EPUB 3.3, section 4.4). The
/// encryption file of the container names each of them with a method, which mixes the start of the file with a key made from an identifier
/// of the package. Whatever draws with the fonts of a book reads them through <see cref="Readable"/>; the resources of the book keep the
/// bytes the container holds, so that a saved book is as obfuscated as the one that was opened.
/// </summary>
public sealed class ObfuscatedFonts
{
    /// <summary>How many bytes from the start of a font each method mixes with its key.</summary>
    private const int EpubLength = 1040, AdobeLength = 1024;

    private readonly FrozenDictionary<string, string> _methods;
    private readonly ImmutableArray<string> _identifiers;

    private ObfuscatedFonts( FrozenDictionary<string, string> methods, ImmutableArray<string> identifiers )
    {
        _methods = methods;
        _identifiers = identifiers;
    }

    /// <summary>The obfuscated fonts of a book with these resources and this package metadata; none for a book without an encryption file or with one that cannot be read.</summary>
    public static ObfuscatedFonts Of( IReadOnlyDictionary<string, ImmutableArray<byte>> resources, ImmutableArray<MetadataItem> metadata ) =>
        new( Methods( resources ), [ .. metadata.Where( item => item.Name == EpubElements.Identifier ).Select( item => item.Value ) ] );

    /// <summary>
    /// The font file at a book path as a program can load it. It is the file as given where the book does not name it as obfuscated, where it is
    /// a font already, as some tools leave it, or where no identifier of the package opens it.
    /// </summary>
    public ImmutableArray<byte> Readable( string path, ImmutableArray<byte> font )
    {
        if ( IsFont( font ) || !_methods.TryGetValue( path, out var method ) )
            return font;

        // The specification takes the unique identifier and Adobe's tools any that is a UUID. Only the right one gives a font.
        foreach ( var identifier in _identifiers )
        {
            if ( Opened( font, method, identifier ) is { } opened && IsFont( opened ) )
                return opened;
        }

        return font;
    }

    /// <summary>The resources that the encryption file names with a method other than those of the fonts, so that only the key of a reading system opens them.</summary>
    internal static FrozenSet<string> Protected( IReadOnlyDictionary<string, ImmutableArray<byte>> resources ) => Methods( resources )
        .Where( entry => entry.Value is not ( EncryptionNames.EpubObfuscation or EncryptionNames.AdobeObfuscation ) )
        .Select( entry => entry.Key )
        .ToFrozenSet( StringComparer.Ordinal );

    private static ImmutableArray<byte>? Opened( ImmutableArray<byte> font, string method, string identifier ) => method switch
    {
        // EPUB 3.3 §4.4.3 mandates SHA-1 for font interoperability. This identifier is never used for authentication.
#pragma warning disable CA5350
        EncryptionNames.EpubObfuscation => Mixed( font, SHA1.HashData( Encoding.UTF8.GetBytes( WithoutWhiteSpace( identifier ) ) ), EpubLength ),
#pragma warning restore CA5350
        EncryptionNames.AdobeObfuscation when Guid.TryParse( identifier[ ( identifier.LastIndexOf( ':' ) + 1 ) .. ], out var uuid ) => Mixed( font, uuid.ToByteArray( true ), AdobeLength ),
        _ => null
    };

    /// <summary>The file with its first bytes combined with the key, repeated as often as needed, by exclusive or; doing it twice gives the file back.</summary>
    private static ImmutableArray<byte> Mixed( ImmutableArray<byte> font, byte[] key, int length )
    {
        var bytes = font.AsSpan().ToArray();
        for ( var index = 0; index < Math.Min( length, bytes.Length ); index ++ )
        {
            bytes[ index ] ^= key[ index % key.Length ];
        }

        return ImmutableCollectionsMarshal.AsImmutableArray( bytes );
    }

    /// <summary>The identifier without the white space of XML, which the specification leaves out of the key.</summary>
    private static string WithoutWhiteSpace( string identifier ) => string.Concat( identifier.Where( character => character is not ( ' ' or '\t' or '\r' or '\n' ) ) );

    private static bool IsFont( ImmutableArray<byte> bytes ) => BinaryFormat.FontExtension( bytes.AsSpan() ) is not null;

    /// <summary>The method the encryption file states for each resource it names, by book path. An entry that cannot be read names none.</summary>
    private static FrozenDictionary<string, string> Methods( IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        Dictionary<string, string> methods = new( StringComparer.Ordinal );
        foreach ( var data in EncryptedData( resources ) )
        {
            if ( Value( data, EncryptionNames.CipherReference, EncryptionNames.Uri ) is { } reference
                && Value( data, EncryptionNames.EncryptionMethod, EncryptionNames.Algorithm ) is { } method
                && BookPath( reference ) is { } path )
            {
                methods.TryAdd( path, method );
            }
        }

        return methods.ToFrozenDictionary( StringComparer.Ordinal );
    }

    private static IEnumerable<XElement> EncryptedData( IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        if ( !resources.TryGetValue( EpubFormat.EncryptionPath, out var encryption ) )
            return [];
        try
        {
            return Book.ReadXml( encryption ).Descendants().Where( element => element.Name.LocalName == EncryptionNames.EncryptedData );
        }
        catch ( XmlException )
        {
            return [];
        }
    }

    /// <summary>The attribute of the first element of that name an entry holds, whichever prefix the file gives the names.</summary>
    private static string? Value( XElement data, string element, string attribute ) =>
        ( string? ) data.Descendants().FirstOrDefault( child => child.Name.LocalName == element )?.Attribute( attribute );

    /// <summary>The resource a reference from the root of the container names, or null for one that leaves the container.</summary>
    private static string? BookPath( string reference )
    {
        try
        {
            return Book.ResolvePath( "", reference.TrimStart( '/' ) );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
