using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// A profile after the metadata of a package document was read into it (#701), such as the metadata.opf Calibre keeps beside a book.
/// <see cref="Stated"/> are the settings the file gave a value, and <see cref="Refused"/> those whose value in the file a print cannot use.
/// </summary>
public sealed record PrintMetadataImport( PrintProfile Profile, ImmutableArray<string> Stated, ImmutableArray<string> Refused )
{
    /// <summary>
    /// Reads the file once into the output-only fields of the profile, by the rules the print reads a book's own metadata by
    /// (<see cref="PrintPackageMetadata"/>). A field the file states replaces what the profile states for it. One it does not state, or
    /// states with a value the print cannot use, stays as the profile has it, and what neither states still comes from the book.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is no package document, or states nothing a print uses.</exception>
    public static PrintMetadataImport Read( PrintProfile profile, ImmutableArray<byte> file )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var fields = PrintPackageMetadata.Read( [ .. PackageDocument.Metadata( Package( file ) ) ] );
        var usable = fields.Keys.ToLookup( key => Accepts( key, PrintSettingValue.Of( fields[ key ] ) ) );
        if ( !usable[ true ].Any() )
        {
            throw new InvalidDataException( PrintModelText.PrintMetadataFileStatesNothing );
        }

        var imported = usable[ true ].Aggregate( profile, ( changed, key ) => PrintProfiles.Set( changed, key, PrintSettingValue.Of( fields[ key ] ) ) );
        return new( imported, InOrder( usable[ true ] ), InOrder( usable[ false ] ) );
    }

    private static bool Accepts( string key, PrintSettingValue value ) =>
        PrintSettingRegistry.Find( key )!.Accepts( value ) && ( key != PrintOutputMetadata.LanguageKey || PrintOutputMetadata.IsLanguage( value.Text ) );

    private static ImmutableArray<string> InOrder( IEnumerable<string> keys ) => [ .. PrintOutputMetadata.SettingKeys.Intersect( keys, StringComparer.Ordinal ) ];

    private static XDocument Package( ImmutableArray<byte> file )
    {
        try
        {
            if ( Book.ReadXml( file ) is { Root.Name.LocalName: EpubElements.Package } package )
                return package;
        }
        catch ( XmlException )
        {
            // The parser names the fault in its own language, so the catalog's message stands for it.
        }

        throw new InvalidDataException( PrintModelText.PrintMetadataFileNotPackage );
    }
}
