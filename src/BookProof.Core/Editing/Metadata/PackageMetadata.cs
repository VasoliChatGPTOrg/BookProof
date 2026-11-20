using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace BookProof.Core;

/// <summary>One element of the package metadata, in document order, and whether it holds a single value that can be edited.</summary>
public sealed record MetadataEntry( int Position, string Name, string Value, bool Editable );

/// <summary>
/// The package metadata as the metadata editor shows it: the main title, the first author, the language and the
/// package's unique identifier, followed by every other metadata element with its current value.
/// </summary>
public sealed record MetadataForm( string Title, string Creator, string Language, string Identifier, ImmutableArray<MetadataEntry> Others )
{
    /// <summary>Whether both forms hold the same values for the same elements.</summary>
    public bool SameValues( MetadataForm other ) => Title == other.Title && Creator == other.Creator && Language == other.Language && Identifier == other.Identifier
        && Others.SequenceEqual( other.Others );
}

/// <summary>
/// Reads and edits EPUB package metadata in place. Every element, attribute, refinement and unknown field stays in the
/// package; only changed values are written, and a missing title, author, language or identifier is added only when
/// it is given a value that the active profile permits.
/// </summary>
public static class PackageMetadata
{
    private const string GeneratedIdentifierId = "bookproof-identifier";
    private static readonly XNamespace DublinCore = XmlNamespaces.DublinCore;

    /// <summary>The main title, author, language and identifier elements, which the form edits by name.</summary>
    private sealed record PrimaryElements( XElement? Title, XElement? Creator, XElement? Language, XElement? Identifier )
    {
        internal bool Contains( XElement element ) => ReferenceEquals( element, Title ) || ReferenceEquals( element, Creator )
            || ReferenceEquals( element, Language ) || ReferenceEquals( element, Identifier );
    }

    public static bool CanEdit( Book book ) => book.IsEpub && book.PackagePath is not null;

    public static MetadataForm Read( Book book )
    {
        var metadata = MetadataElement( Package( book ) );
        var primary = Primary( metadata );
        return new( Value( primary.Title ),
            Value( primary.Creator ),
            Value( primary.Language ),
            Value( primary.Identifier ),
            [ .. metadata.Elements()
                .Select( ( element, position ) => ( Element: element, Position: position ) )
                .Where( entry => !primary.Contains( entry.Element ) )
                .Select( entry => new MetadataEntry( entry.Position, DisplayName( entry.Element ), Value( entry.Element ), IsEditable( entry.Element ) ) ) ] );
    }

    /// <summary>Writes the changed values of <paramref name="form"/> into the package and derives the book's metadata again.</summary>
    internal static void Apply( Book book, MetadataForm form, ValidationProfile profile )
    {
        var path = book.PackagePath ?? throw new InvalidDataException( ErrorText.OpenAnEPUBRevisionToEditItsMetadata );
        var package = Package( book );
        var metadata = MetadataElement( package );
        var primary = Primary( metadata );
        var elements = metadata.Elements().ToArray();
        if ( form.Others.Any( entry => entry.Position >= elements.Length || primary.Contains( elements[ entry.Position ] ) || DisplayName( elements[ entry.Position ] ) != entry.Name ) )
        {
            throw new InvalidOperationException( ErrorText.TheMetadataChangedBeforeItWasApplied );
        }

        SetPrimary( metadata, primary.Title, EpubElements.Title, form.Title, value => Required( value, ErrorText.EnterABookTitle ), profile );
        SetPrimary( metadata, primary.Creator, EpubElements.Creator, form.Creator, value => value.Trim(), profile );
        SetPrimary( metadata, primary.Language, EpubElements.Language, form.Language, value => LanguageTag.Normalize( value.Trim() ), profile );
        var identifier = SetPrimary( metadata, primary.Identifier, EpubElements.Identifier, form.Identifier, value => Required( value, ErrorText.EnterABookIdentifier ), profile );
        if ( primary.Identifier is null && identifier is not null )
        {
            LinkUniqueIdentifier( package, identifier );
        }

        foreach ( var entry in form.Others )
        {
            var element = elements[ entry.Position ];
            if ( entry.Value == Value( element ) )
                continue;
            if ( !IsEditable( element ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.MetadataEntryCannotBeEdited, entry.Name ) );
            }

            SetValue( element, entry.Value );
        }

        Write( book, path, package );
    }

    /// <summary>
    /// Changes an existing element's value, or adds a missing element that was given a value. An unchanged value is
    /// neither validated nor rewritten, so existing spelling and casing stay as they are.
    /// </summary>
    private static XElement? SetPrimary( XElement metadata, XElement? element, string name, string value, Func<string, string> validate, ValidationProfile profile )
    {
        if ( value == Value( element ) )
            return element;
        value = validate( value );
        if ( element is not null )
        {
            SetValue( element, value );
            return element;
        }

        if ( value.Length == 0 )
            return null;
        if ( !profile.AllowedMetadata.Contains( name ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheActiveProfileDoesNotPermitMetadata, name ) );
        }

        if ( metadata.GetPrefixOfNamespace( DublinCore ) is null )
        {
            metadata.SetAttributeValue( XNamespace.Xmlns + XmlNamespaces.DublinCorePrefix, XmlNamespaces.DublinCore );
        }

        var added = new XElement( DublinCore + name, Checked( value, name ) );
        metadata.Add( added );
        return added;
    }

    /// <summary>Points the package's unique-identifier at an identifier that was added because none existed.</summary>
    private static void LinkUniqueIdentifier( XDocument package, XElement identifier )
    {
        var root = package.Root!;
        var ids = package.Descendants().Attributes( MarkupAttributes.Id ).Select( attribute => attribute.Value ).ToHashSet( StringComparer.Ordinal );
        var id = ( string? ) root.Attribute( MarkupAttributes.UniqueIdentifier ) is { Length: > 0 } declared && !ids.Contains( declared ) ? declared : GeneratedIdentifierId;
        for ( var suffix = 2; ids.Contains( id ); suffix ++ )
        {
            id = GeneratedIdentifierId + "-" + suffix;
        }

        identifier.SetAttributeValue( MarkupAttributes.Id, id );
        root.SetAttributeValue( MarkupAttributes.UniqueIdentifier, id );
    }

    private static PrimaryElements Primary( XElement metadata )
    {
        var unique = ( string? ) metadata.Document?.Root?.Attribute( MarkupAttributes.UniqueIdentifier );
        var identifiers = metadata.Elements( DublinCore + EpubElements.Identifier ).ToArray();
        return new( metadata.Elements( DublinCore + EpubElements.Title ).FirstOrDefault(),
            metadata.Elements( DublinCore + EpubElements.Creator ).FirstOrDefault(),
            metadata.Elements( DublinCore + EpubElements.Language ).FirstOrDefault(),
            identifiers.FirstOrDefault( identifier => unique is not null && ( string? ) identifier.Attribute( MarkupAttributes.Id ) == unique ) ?? identifiers.FirstOrDefault() );
    }

    private static string Required( string value, string message )
    {
        var trimmed = value.Trim();
        return trimmed.Length > 0 ? trimmed : throw new InvalidDataException( message );
    }

    private static XDocument Package( Book book )
        => Book.ReadXml( book.Resources[ book.PackagePath ?? throw new InvalidDataException( ErrorText.OpenAnEPUBRevisionToEditItsMetadata ) ] );

    private static XElement MetadataElement( XDocument package )
        => package.Root?.Elements().FirstOrDefault( element => element.Name.LocalName == EpubElements.Metadata )
            ?? throw new InvalidDataException( ErrorText.ThePackageHasNoMetadataElement );

    /// <summary>EPUB 2 named meta elements keep their value in a content attribute rather than in text.</summary>
    private static bool UsesContentAttribute( XElement element ) => element.Attribute( MarkupAttributes.Content ) is not null && element.Value.Trim().Length == 0;

    private static bool IsEditable( XElement element ) => !element.HasElements && ( UsesContentAttribute( element ) || element.Value.Trim().Length > 0 );

    private static string Value( XElement? element )
    {
        if ( element is null )
            return "";
        return UsesContentAttribute( element ) ? ( string ) element.Attribute( MarkupAttributes.Content )! : element.Value.Trim();
    }

    private static void SetValue( XElement element, string value )
    {
        if ( value.Trim().Length == 0 )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.MetadataValueCannotBeEmpty, DisplayName( element ) ) );
        }

        Checked( value, DisplayName( element ) );
        if ( UsesContentAttribute( element ) )
        {
            element.SetAttributeValue( MarkupAttributes.Content, value );
        }
        else
        {
            element.Value = value;
        }
    }

    private static string Checked( string value, string name )
    {
        try
        {
            XmlConvert.VerifyXmlChars( value );
        }
        catch ( XmlException )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.MetadataValueHasCharactersXmlCannotHold, name ) );
        }

        return value;
    }

    /// <summary>The element's prefixed name with the property or name it describes and the element it refines.</summary>
    private static string DisplayName( XElement element )
    {
        var prefix = element.GetPrefixOfNamespace( element.Name.Namespace );
        var name = prefix is { Length: > 0 } ? prefix + ":" + element.Name.LocalName : element.Name.LocalName;
        if ( ( ( string? ) element.Attribute( MarkupAttributes.Property ) ?? ( string? ) element.Attribute( MarkupAttributes.Name ) ) is { } described )
        {
            name += " " + described;
        }

        return ( string? ) element.Attribute( MarkupAttributes.Refines ) is { } refined ? name + " " + refined : name;
    }

    /// <summary>Writes the package as UTF-8 with its declaration and derives the book's metadata from it.</summary>
    private static void Write( Book book, string path, XDocument package )
    {
        var text = package.ToString( SaveOptions.DisableFormatting );
        if ( package.Declaration is { } declaration )
        {
            var encoding = declaration.Encoding is null || declaration.Encoding.Equals( "utf-8", StringComparison.OrdinalIgnoreCase ) ? declaration.Encoding : "utf-8";
            text = new XDeclaration( declaration.Version, encoding, declaration.Standalone ) + text;
        }

        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( text ) ];
        book.ReadPackageMetadata( package );
    }
}
