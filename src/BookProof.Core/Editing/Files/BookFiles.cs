using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace BookProof.Core;

/// <summary>
/// Adds, renames, removes and reorders the files of an EPUB revision. Each operation changes the resources, the
/// manifest and the spine together, and a rename rewrites every link, source and CSS URL that leads to the file, so a
/// revision transaction can apply it as one step. A file that is still referenced is never removed.
/// </summary>
public static class BookFiles
{
    private const string GeneratedDocumentId = "bookproof-document";
    private const string DocumentExtension = EpubFormat.XhtmlExtension;
    private const string StylesheetRelation = "stylesheet";
    private static readonly Regex FileName = new( @"^[\p{L}\p{N}_-][\p{L}\p{N}._-]*$", RegexOptions.Compiled );
    private static readonly Regex CssUrl = new( @"url\(\s*(?<quote>['""]?)(?<value>[^'""\)]+)\k<quote>\s*\)", RegexOptions.Compiled );
    private static readonly Regex CssImport = new( @"@import\s+(?<quote>['""])(?<value>[^'""]+)\k<quote>", RegexOptions.Compiled );

    /// <summary>A reference in one text resource to another resource, located at its value in the source.</summary>
    private sealed record ResourceReference( string From, int Start, int Length, string Target, string Suffix, bool Css );

    /// <summary>The folder a resource lives in, including its trailing separator.</summary>
    public static string Folder( string path ) => path.Contains( '/' ) ? path[ .. ( path.LastIndexOf( '/' ) + 1 ) ] : "";

    /// <summary>Adds an XHTML document with a title heading after <paramref name="after"/> in the spine, linked to the same stylesheets.</summary>
    internal static string AddDocument( Book book, string name, string title, string? after )
    {
        var package = Package( book );
        if ( !name.EndsWith( DocumentExtension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( ErrorText.ANewDocumentMustBeXhtml );
        }

        var path = NewPath( book, Folder( after ?? book.PackagePath! ), name );
        title = title.Trim().Length > 0 ? title.Trim() : throw new InvalidDataException( ErrorText.EnterADocumentTitle );
        IEnumerable<string> stylesheets = after is null ? [] : References( book, after ).Where( reference => !reference.Css && IsStylesheet( book, reference.Target ) ).Select( reference => reference.Target ).Distinct();
        var links = string.Concat( stylesheets.Select( stylesheet => $"<link rel=\"{StylesheetRelation}\" type=\"{EpubFormat.Css}\" href=\"{SecurityElement.Escape( Link( path, stylesheet ) )}\"/>" ) );
        var language = book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value is { Length: > 0 } tag ? $" xml:lang=\"{SecurityElement.Escape( tag )}\" lang=\"{SecurityElement.Escape( tag )}\"" : "";
        var heading = SecurityElement.Escape( title );
        book.Resources.Add( path,
            [ .. Encoding.UTF8.GetBytes( $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<html xmlns=\"{XmlNamespaces.Xhtml}\" xmlns:epub=\"{XmlNamespaces.Epub}\"{language}>\n<head>\n<title>{heading}</title>{links}\n</head>\n<body>\n<h1>{heading}</h1>\n</body>\n</html>\n" ) ] );

        var root = package.Root!;
        var ns = root.Name.Namespace;
        var ids = package.Descendants().Attributes( MarkupAttributes.Id ).Select( attribute => attribute.Value ).ToHashSet( StringComparer.Ordinal );
        var id = GeneratedDocumentId;
        for ( var suffix = 2; ids.Contains( id ); suffix ++ )
        {
            id = GeneratedDocumentId + "-" + suffix;
        }

        Section( package, EpubElements.Manifest ).Add( new XElement( ns + EpubElements.Item,
            new XAttribute( MarkupAttributes.Id, id ),
            new XAttribute( MarkupAttributes.Href, Link( book.PackagePath!, path ) ),
            new XAttribute( MarkupAttributes.MediaType, EpubFormat.Xhtml ) ) );
        var itemref = new XElement( ns + EpubElements.Itemref, new XAttribute( MarkupAttributes.Idref, id ) );
        if ( after is not null && SpineEntry( book, package, after ) is { } previous )
        {
            previous.AddAfterSelf( itemref );
        }
        else
        {
            Section( package, EpubElements.Spine ).Add( itemref );
        }

        PackageDocument.Write( book, package );
        return path;
    }

    /// <summary>Renames a file within its folder and rewrites every reference to it; returns the new path.</summary>
    internal static string Rename( Book book, string path, string name )
    {
        _ = Package( book );
        RequireChangeable( book, path );
        if ( !string.Equals( Path.GetExtension( name ), Path.GetExtension( path ), StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.KeepTheFileExtension, Path.GetExtension( path ) ) );
        }

        var target = NewPath( book, Folder( path ), name );
        foreach ( var group in References( book ).Where( reference => reference.Target == path ).GroupBy( reference => reference.From ) )
        {
            var from = group.Key == path ? target : group.Key;
            var source = book.GetResourceSource( group.Key );
            foreach ( var reference in group.OrderByDescending( reference => reference.Start ) )
            {
                var value = Link( from, target ) + reference.Suffix;
                source = source[ .. reference.Start ] + ( reference.Css ? value : SecurityElement.Escape( value ) ) + source[ ( reference.Start + reference.Length ) .. ];
            }

            book.Resources[ group.Key ] = [ .. Encoding.UTF8.GetBytes( source ) ];
        }

        var bytes = book.Resources[ path ];
        book.Resources.Remove( path );
        book.Resources.Add( target, bytes );
        return target;
    }

    /// <summary>Removes a file that nothing references, with its manifest item and spine entry.</summary>
    internal static void Remove( Book book, string path )
    {
        var package = Package( book );
        RequireChangeable( book, path );
        if ( TableOfContents.NavigationPath( book ) == path )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheNavigationDocumentCannotBeRemoved, path ) );
        }

        if ( book.Documents.Count == 1 && book.Documents[ 0 ].Path == path )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheOnlyDocumentCannotBeRemoved, path ) );
        }

        var references = References( book ).Where( reference => reference.Target == path && reference.From != path && reference.From != book.PackagePath ).ToArray();
        if ( references.Length > 0 )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheFileIsStillReferenced, path, references.Length, references[ 0 ].From ) );
        }

        var items = ManifestItems( book, package, path ).ToArray();
        var ids = items.Select( item => ( string? ) item.Attribute( MarkupAttributes.Id ) ).OfType<string>().ToHashSet( StringComparer.Ordinal );
        foreach ( var itemref in Section( package, EpubElements.Spine ).Elements().Where( itemref => ids.Contains( ( string? ) itemref.Attribute( MarkupAttributes.Idref ) ?? "" ) ).ToArray() )
        {
            itemref.Remove();
        }

        foreach ( var item in items )
        {
            item.Remove();
        }

        // Guide references point at documents by path rather than through the manifest.
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        foreach ( var reference in package.Descendants().Where( element => element.Name.LocalName == EpubElements.Reference && ( string? ) element.Attribute( MarkupAttributes.Href ) is { } href && Resolve( paths, book.PackagePath!, href )?.Target == path ).ToArray() )
        {
            reference.Remove();
        }

        PackageDocument.Write( book, package );
        book.Resources.Remove( path );
    }

    /// <summary>Moves a spine document <paramref name="offset"/> places earlier or later in reading order.</summary>
    internal static void Move( Book book, string path, int offset )
    {
        var package = Package( book );
        var entry = SpineEntry( book, package, path ) ?? throw new InvalidDataException( ErrorText.Format( ErrorText.TheDocumentIsNotInTheSpine, path ) );
        var spine = Section( package, EpubElements.Spine ).Elements( entry.Name ).ToList();
        var index = spine.IndexOf( entry ) + offset;
        if ( offset == 0 || index < 0 || index >= spine.Count )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheDocumentCannotMoveFurther, path ) );
        }

        var neighbor = spine[ index ];
        entry.Remove();
        if ( offset < 0 )
        {
            neighbor.AddBeforeSelf( entry );
        }
        else
        {
            neighbor.AddAfterSelf( entry );
        }

        PackageDocument.Write( book, package );
    }

    private static XDocument Package( Book book ) => book.IsEpub && book.PackagePath is not null ? PackageDocument.Read( book ) : throw new InvalidDataException( ErrorText.OpenAnEPUBRevisionToChangeItsFiles );

    private static XElement Section( XDocument package, string name ) => package.Root?.Elements().FirstOrDefault( element => element.Name.LocalName == name )
        ?? throw new InvalidDataException( ErrorText.Format( ErrorText.ThePackageHasNoSection, name ) );

    private static void RequireChangeable( Book book, string path )
    {
        if ( !book.Resources.ContainsKey( path ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.ResourceNoLongerExists, path ) );
        }

        if ( path == book.PackagePath || path == EpubFormat.MimetypePath || path.StartsWith( EpubFormat.ContainerDirectory, StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.TheFileBelongsToTheContainer, path ) );
        }
    }

    /// <summary>A new file in <paramref name="folder"/> named <paramref name="name"/> that no existing file uses, ignoring case.</summary>
    private static string NewPath( Book book, string folder, string name )
    {
        name = name.Trim();
        if ( !FileName.IsMatch( name ) )
        {
            throw new InvalidDataException( ErrorText.EnterAFileName );
        }

        var path = folder + name;
        return book.Resources.Keys.Any( existing => existing.Equals( path, StringComparison.OrdinalIgnoreCase ) )
            ? throw new InvalidDataException( ErrorText.Format( ErrorText.AFileWithThatNameExists, path ) )
            : path;
    }

    private static IEnumerable<XElement> ManifestItems( Book book, XDocument package, string path ) => Section( package, EpubElements.Manifest ).Elements()
        .Where( item => ( string? ) item.Attribute( MarkupAttributes.Href ) is { } href && Resolve( book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal ), book.PackagePath!, href )?.Target == path );

    private static XElement? SpineEntry( Book book, XDocument package, string path )
    {
        var ids = ManifestItems( book, package, path ).Select( item => ( string? ) item.Attribute( MarkupAttributes.Id ) ).OfType<string>().ToHashSet( StringComparer.Ordinal );
        return Section( package, EpubElements.Spine ).Elements().FirstOrDefault( itemref => ids.Contains( ( string? ) itemref.Attribute( MarkupAttributes.Idref ) ?? "" ) );
    }

    private static bool IsStylesheet( Book book, string path ) => book.FindResource( path )?.MediaType == EpubFormat.Css;

    /// <summary>The link from <paramref name="from"/> to <paramref name="to"/>, which names the file itself when both are the same.</summary>
    private static string Link( string from, string to ) => SourceNavigation.Relative( from, to ) is { Length: > 0 } relative ? relative : Path.GetFileName( to );

    /// <summary>Every reference in the book's text resources, or only in <paramref name="only"/>, to another resource.</summary>
    private static IEnumerable<ResourceReference> References( Book book, string? only = null )
    {
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        foreach ( var path in only is null ? book.Resources.Keys.ToArray() : [ only ] )
        {
            if ( book.FindResource( path ) is not { IsText: true } resource )
                continue;
            var source = book.GetResourceSource( path );
            var css = resource.MediaType == EpubFormat.Css;
            foreach ( var ( start, length, value ) in css ? CssValues( source ) : XmlValues( source ) )
            {
                if ( Resolve( paths, path, value ) is { } resolved )
                {
                    yield return new( path, start, length, resolved.Target, resolved.Suffix, css );
                }
            }
        }
    }

    private static IEnumerable<( int Start, int Length, string Value )> XmlValues( string source )
    {
        SourceElement[] elements;
        try
        {
            elements = [ .. SourceXml.Read( source ) ];
        }
        catch ( XmlException )
        {
            return [];
        }

        return elements
            .SelectMany( element => element.Attributes )
            .Where( attribute => HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Local ) && ( attribute.Namespace.Length == 0 || attribute.Namespace == XmlNamespaces.Xlink ) )
            .Select( attribute => ( attribute.ValueStart, attribute.ValueLength, attribute.Value ) );
    }

    private static IEnumerable<( int Start, int Length, string Value )> CssValues( string source ) => CssUrl.Matches( source )
        .Concat( CssImport.Matches( source ) )
        .Select( match => match.Groups[ "value" ] )
        .Select( value => ( value.Index, value.Length, value.Value.Trim() ) );

    /// <summary>The resource a reference leads to and the query or fragment after its path; null for fragment-only, remote or missing targets.</summary>
    private static ( string Target, string Suffix )? Resolve( IReadOnlySet<string> paths, string from, string value )
    {
        var cut = value.IndexOfAny( [ '#', '?' ] );
        if ( cut == 0 || value.Length == 0 )
            return null;
        try
        {
            return ( SourceNavigation.Resolve( paths, from, value ).Path, cut < 0 ? "" : value[ cut .. ] );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
