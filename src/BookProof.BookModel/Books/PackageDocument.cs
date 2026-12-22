using System.Text;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

/// <summary>Reads and writes the EPUB package document while keeping its declaration and whitespace.</summary>
public static class PackageDocument
{
    public static XDocument Read( Book book ) => Book.ReadXml( book.Resources[ book.PackagePath ?? throw new InvalidDataException( BookModelErrors.EPUBPackagePathIsMissing ) ] );

    /// <summary>The metadata entries of a package document in their order, whether it is a book's own or stands beside one (#701).</summary>
    public static IEnumerable<MetadataItem> Metadata( XDocument package ) => EpubFormat.PackageChildren( package, EpubElements.Metadata )
        .Select( item => new MetadataItem( item.Name.LocalName,
            item.Value.Trim(),
            string.Join( "; ", item.Attributes().Select( attribute => $"{attribute.Name.LocalName}={attribute.Value}" ) ),
            ( string? ) item.Attribute( MarkupAttributes.Property ) ?? ( string? ) item.Attribute( MarkupAttributes.Name ) ) );

    /// <summary>Writes the package as UTF-8 with its declaration and derives the book's metadata from it.</summary>
    public static void Write( Book book, XDocument package )
    {
        var text = package.ToString( SaveOptions.DisableFormatting );
        if ( package.Declaration is { } declaration )
        {
            var encoding = declaration.Encoding is null || declaration.Encoding.Equals( "utf-8", StringComparison.OrdinalIgnoreCase ) ? declaration.Encoding : "utf-8";
            text = new XDeclaration( declaration.Version, encoding, declaration.Standalone ) + text;
        }

        book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( text ) ];
        book.ReadPackageMetadata( package );
    }
}
