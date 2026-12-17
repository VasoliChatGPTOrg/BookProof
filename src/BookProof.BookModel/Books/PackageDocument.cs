using Vipl.BookProof.BookModel.Localization;
using System.Text;
using System.Xml.Linq;

namespace Vipl.BookProof.BookModel;

/// <summary>Reads and writes the EPUB package document while keeping its declaration and whitespace.</summary>
public static class PackageDocument
{
    public static XDocument Read( Book book ) => Book.ReadXml( book.Resources[ book.PackagePath ?? throw new InvalidDataException( BookModelErrors.EPUBPackagePathIsMissing ) ] );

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
