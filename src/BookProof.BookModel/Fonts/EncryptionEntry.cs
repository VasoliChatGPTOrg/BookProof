using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.BookModel;

/// <summary>One file that the encryption file of the container names (EPUB 3.3, section 4.2.6.3.2), whichever prefix it gives the names.</summary>
internal sealed record EncryptionEntry( XElement Data )
{
    /// <summary>The method the entry states for its file.</summary>
    internal string? Method => ( string? ) Attribute( EncryptionNames.EncryptionMethod, EncryptionNames.Algorithm );

    /// <summary>The book path of the file, or null for a reference that is missing or leaves the container.</summary>
    internal string? Path
    {
        get
        {
            // A reference counts from the root of the container.
            if ( ( string? ) Attribute( EncryptionNames.CipherReference, EncryptionNames.Uri ) is not { } reference )
                return null;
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

    internal void Set( string element, string attribute, string value ) => Attribute( element, attribute )?.SetValue( value );

    /// <summary>The encryption file of a book with these resources; null where there is none or it cannot be read.</summary>
    internal static XDocument? Read( IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        if ( !resources.TryGetValue( EpubFormat.EncryptionPath, out var encryption ) )
            return null;
        try
        {
            return Book.ReadXml( encryption );
        }
        catch ( XmlException )
        {
            return null;
        }
    }

    internal static IEnumerable<EncryptionEntry> All( XDocument? encryption ) => encryption is null ? [] : encryption.Descendants()
        .Where( element => element.Name.LocalName == EncryptionNames.EncryptedData )
        .Select( element => new EncryptionEntry( element ) );

    /// <summary>The attribute of the first element of that name the entry holds.</summary>
    private XAttribute? Attribute( string element, string attribute ) => Data.Descendants().FirstOrDefault( child => child.Name.LocalName == element )?.Attribute( attribute );
}
