using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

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

    private readonly ImmutableArray<string> _identifiers;

    private ObfuscatedFonts( FrozenDictionary<string, string> methods, ImmutableArray<string> identifiers )
    {
        Methods = methods;
        _identifiers = identifiers;
    }

    /// <summary>The method the encryption file states for each resource it names, by book path. An entry that cannot be read names none.</summary>
    internal FrozenDictionary<string, string> Methods { get; }

    /// <summary>The obfuscated fonts of a book with these resources and this package metadata; none for a book without an encryption file or with one that cannot be read.</summary>
    public static ObfuscatedFonts Of( IReadOnlyDictionary<string, ImmutableArray<byte>> resources, ImmutableArray<MetadataItem> metadata ) =>
        new( MethodsOf( resources ), [ .. metadata.Where( item => item.Name == EpubElements.Identifier ).Select( item => item.Value ) ] );

    /// <summary>
    /// The font file at a book path as a program can load it. It is the file as given where the book does not name it as obfuscated, where it is
    /// a font already, as some tools leave it, or where no identifier of the package opens it.
    /// </summary>
    public ImmutableArray<byte> Readable( string path, ImmutableArray<byte> font )
    {
        if ( IsFont( font ) || !Methods.TryGetValue( path, out var method ) )
            return font;

        // The specification takes the unique identifier and Adobe's tools any that is a UUID. Only the right one gives a font.
        foreach ( var identifier in _identifiers )
        {
            if ( Mixed( font, method, identifier ) is { } opened && IsFont( opened ) )
                return opened;
        }

        return font;
    }

    /// <summary>The resources that the encryption file names with a method other than those of the fonts, so that only the key of a reading system opens them.</summary>
    internal static FrozenSet<string> Protected( IReadOnlyDictionary<string, ImmutableArray<byte>> resources ) => MethodsOf( resources )
        .Where( entry => !Knows( entry.Value ) )
        .Select( entry => entry.Key )
        .ToFrozenSet( StringComparer.Ordinal );

    /// <summary>Whether the method is one of the two that obfuscate a font, which this program can open and apply.</summary>
    internal static bool Knows( string method ) => method is EncryptionNames.EpubObfuscation or EncryptionNames.AdobeObfuscation;

    /// <summary>The key a method makes from an identifier of the package, or null where it can make none.</summary>
    internal static byte[]? Key( string method, string identifier ) => method switch
    {
        // EPUB 3.3 §4.4.3 mandates SHA-1 for font interoperability. This identifier is never used for authentication.
#pragma warning disable CA5350
        EncryptionNames.EpubObfuscation => SHA1.HashData( Encoding.UTF8.GetBytes( WithoutWhiteSpace( identifier ) ) ),
#pragma warning restore CA5350
        EncryptionNames.AdobeObfuscation when Guid.TryParse( identifier[ ( identifier.LastIndexOf( ':' ) + 1 ) .. ], out var uuid ) => uuid.ToByteArray( true ),
        _ => null
    };

    /// <summary>
    /// The file with its first bytes combined with the key of the method, repeated as often as needed, by exclusive or; doing it twice gives the
    /// file back. Null where the method makes no key from the identifier.
    /// </summary>
    internal static ImmutableArray<byte>? Mixed( ImmutableArray<byte> font, string method, string identifier )
    {
        if ( Key( method, identifier ) is not { } key )
            return null;
        var bytes = font.AsSpan().ToArray();
        for ( var index = 0; index < Math.Min( method == EncryptionNames.EpubObfuscation ? EpubLength : AdobeLength, bytes.Length ); index ++ )
        {
            bytes[ index ] ^= key[ index % key.Length ];
        }

        return ImmutableCollectionsMarshal.AsImmutableArray( bytes );
    }

    /// <summary>The identifier without the white space of XML, which the specification leaves out of the key.</summary>
    private static string WithoutWhiteSpace( string identifier ) => string.Concat( identifier.Where( character => character is not ( ' ' or '\t' or '\r' or '\n' ) ) );

    internal static bool IsFont( ImmutableArray<byte> bytes ) => BinaryFormat.FontExtension( bytes.AsSpan() ) is not null;

    private static FrozenDictionary<string, string> MethodsOf( IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        Dictionary<string, string> methods = new( StringComparer.Ordinal );
        foreach ( var entry in EncryptionEntry.All( EncryptionEntry.Read( resources ) ) )
        {
            if ( entry is { Path: { } path, Method: { } method } )
            {
                methods.TryAdd( path, method );
            }
        }

        return methods.ToFrozenDictionary( StringComparer.Ordinal );
    }
}
