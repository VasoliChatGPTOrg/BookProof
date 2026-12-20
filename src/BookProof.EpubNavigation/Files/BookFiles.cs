using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>
/// Adds, renames, removes and reorders the files of an EPUB revision. Each operation changes the resources, the
/// manifest and the spine together, and a rename rewrites every link, source and CSS URL that leads to the file, so a
/// revision transaction can apply it as one step. A file that is still referenced is never removed.
/// </summary>
public static partial class BookFiles
{
    private const string GeneratedDocumentId = "bookproof-document";
    private const string DocumentExtension = EpubFormat.XhtmlExtension;
    private const string StylesheetRelation = "stylesheet";

    [ GeneratedRegex( @"^[\p{L}\p{N}_-][\p{L}\p{N}._-]*$" ) ]
    private static partial Regex FileName();

    [ GeneratedRegex( """url\(\s*(?<quote>['"]?)(?<value>[^'"\)]+)\k<quote>\s*\)""" ) ]
    private static partial Regex CssUrl();

    [ GeneratedRegex( """@import\s+(?<quote>['"])(?<value>[^'"]+)\k<quote>""" ) ]
    private static partial Regex CssImport();


    /// <summary>A reference in one text resource to another resource, located at its value in the source.</summary>
    private sealed record ResourceReference( string From, int Start, int Length, string Target, string Suffix, bool Css );

    /// <summary>The folder a resource lives in, including its trailing separator.</summary>
    public static string Folder( string path ) => path.Contains( '/' ) ? path[ .. ( path.LastIndexOf( '/' ) + 1 ) ] : "";

    /// <summary>
    /// Adds an XHTML document after <paramref name="after"/> in the spine, linked to the same stylesheets, whose body is a title heading
    /// or, when given, the block markup <paramref name="body"/>.
    /// </summary>
    public static string AddDocument( Book book, string name, string title, string? after, string? body = null )
    {
        var package = Package( book );
        if ( !name.EndsWith( DocumentExtension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( EpubNavigationErrors.ANewDocumentMustBeXhtml );
        }

        var path = NewPath( book, Folder( after ?? book.PackagePath! ), name );
        title = title.Trim().Length > 0 ? title.Trim() : throw new InvalidDataException( EpubNavigationErrors.EnterADocumentTitle );
        var stylesheets = after is null ? [] : References( book, after ).Where( reference => !reference.Css && IsStylesheet( book, reference.Target ) ).Select( reference => reference.Target ).Distinct();
        var links = string.Concat( stylesheets.Select( stylesheet => $"<link rel=\"{StylesheetRelation}\" type=\"{EpubFormat.Css}\" href=\"{SecurityElement.Escape( Link( path, stylesheet ) )}\"/>" ) );
        var language = book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value is { Length: > 0 } tag ? $" xml:lang=\"{SecurityElement.Escape( tag )}\" lang=\"{SecurityElement.Escape( tag )}\"" : "";
        var heading = SecurityElement.Escape( title );
        book.Resources.Add( path,
            [ .. Encoding.UTF8.GetBytes( $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<html xmlns=\"{XmlNamespaces.Xhtml}\" xmlns:epub=\"{XmlNamespaces.Epub}\"{language}>\n<head>\n<title>{heading}</title>{links}\n</head>\n<body>\n{body ?? $"<h1>{heading}</h1>"}\n</body>\n</html>\n" ) ] );

        AddToSpine( book, package, path, after );
        return path;
    }

    /// <summary>Adds a manifest item for a new XHTML document and its spine entry after <paramref name="after"/>, then writes the package.</summary>
    private static void AddToSpine( Book book, XDocument package, string path, string? after )
    {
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
    }

    /// <summary>
    /// Splits a spine document at a boundary between top-level blocks of its body into a new document named
    /// <paramref name="name"/> placed after it. The new document keeps the head and body attributes, and every link to an ID
    /// that moved, including fragment-only links inside either half, is rewritten to the document that now holds it.
    /// </summary>
    internal static string Split( Book book, string path, string expectedSource, int offset, string name )
    {
        var package = Package( book );
        RequireChangeable( book, path );
        _ = SpineEntry( book, package, path ) ?? throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentIsNotInTheSpine, path ) );
        var source = book.GetDocumentSource( path );
        if ( source != expectedSource )
        {
            throw new BookOperationRefusedException( EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied );
        }

        if ( !name.EndsWith( DocumentExtension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( EpubNavigationErrors.ANewDocumentMustBeXhtml );
        }

        var split = SectionBoundary( source, offset );
        var body = SourceXml.Read( source ).First( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } );
        var first = source[ .. split ] + source[ body.CloseStart .. ];
        var second = source[ .. body.OpenEnd ] + source[ split .. ];
        SourceText.ValidateXhtml( first );
        SourceText.ValidateXhtml( second );
        var target = NewPath( book, Folder( path ), name );
        var moved = BodyIds( second );
        var kept = BodyIds( first );
        moved.ExceptWith( kept );
        var paths = book.Resources.Keys.Append( target ).ToImmutableHashSet( StringComparer.Ordinal );
        var others = References( book ).Where( reference => !reference.Css && reference.Target == path && reference.From != path && reference.From != book.PackagePath ).ToArray();
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( RepointHalf( paths, first, path, path, target, moved, kept ) ) ];
        book.Resources.Add( target, [ .. Encoding.UTF8.GetBytes( RepointHalf( paths, second, target, path, target, moved, kept ) ) ] );
        foreach ( var group in others.Where( reference => FragmentId( reference.Suffix ) is { } id && moved.Contains( id ) ).GroupBy( reference => reference.From ) )
        {
            var text = group
                .OrderByDescending( reference => reference.Start )
                .Aggregate( book.GetResourceSource( group.Key ),
                    ( current, reference ) => current[ .. reference.Start ] + SecurityElement.Escape( Link( reference.From, target ) + reference.Suffix ) + current[ ( reference.Start + reference.Length ) .. ] );
            book.Resources[ group.Key ] = [ .. Encoding.UTF8.GetBytes( text ) ];
        }

        AddToSpine( book, package, target, path );
        return target;
    }

    private static string? FragmentId( string suffix ) => suffix.StartsWith( '#' ) ? Uri.UnescapeDataString( suffix[ 1 .. ] ) : null;

    /// <summary>
    /// Rewrites the links of one half of a split document: a link to an ID of the split document goes to the half that now
    /// holds the ID, written relative to <paramref name="half"/>.
    /// </summary>
    private static string RepointHalf( IReadOnlySet<string> paths, string source, string half, string path, string target, HashSet<string> moved, HashSet<string> kept )
    {
        List<( int Start, int Length, string Value )> edits = [];
        foreach ( var ( start, length, value ) in XmlValues( source ) )
        {
            var suffix = value.StartsWith( '#' ) ? value : Resolve( paths, path, value ) is { Target: var resolved, Suffix: var rest } && resolved == path ? rest : null;
            if ( suffix is null || FragmentId( suffix ) is not { } id )
                continue;
            var holder = moved.Contains( id ) ? target : kept.Contains( id ) ? path : null;
            var current = value.StartsWith( '#' ) ? half : path;
            if ( holder is not null && holder != current )
            {
                edits.Add( ( start, length, Link( half, holder ) + suffix ) );
            }
        }

        return edits
            .OrderByDescending( edit => edit.Start )
            .Aggregate( source, ( text, edit ) => text[ .. edit.Start ] + SecurityElement.Escape( edit.Value ) + text[ ( edit.Start + edit.Length ) .. ] );
    }

    /// <summary>The split offset for a caret between top-level body blocks, or at the start or end of one; refuses anything else.</summary>
    private static int SectionBoundary( string source, int offset )
    {
        var elements = SourceXml.Read( source ).ToArray();
        var body = elements.FirstOrDefault( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } )
            ?? throw new InvalidDataException( EpubNavigationErrors.SectionBreaksBelongBetweenTopLevelBlocks );
        var blocks = elements.Where( element => element.Depth == body.Depth + 1 && element.Start >= body.OpenEnd && element.End <= body.CloseStart ).ToArray();
        var holder = blocks.FirstOrDefault( block => block.Start < offset && offset < block.End );
        var split = holder switch
        {
            null => offset,
            { Empty: false } when offset == holder.OpenEnd => holder.Start,
            { Empty: false } when offset == holder.CloseStart => holder.End,
            _ => throw new InvalidDataException( EpubNavigationErrors.SectionBreaksBelongBetweenTopLevelBlocks )
        };
        if ( split < body.OpenEnd || split > body.CloseStart || !blocks.Any( block => block.End <= split ) || !blocks.Any( block => block.Start >= split ) )
        {
            throw new InvalidDataException( EpubNavigationErrors.SectionBreaksBelongBetweenTopLevelBlocks );
        }

        return split;
    }

    private static HashSet<string> BodyIds( string source ) => SourceXml.Read( source )
        .Where( element => element.InBody && !string.IsNullOrEmpty( element.Id ) )
        .Select( element => element.Id! )
        .ToHashSet( StringComparer.Ordinal );

    /// <summary>Renames a file within its folder and rewrites every reference to it; returns the new path.</summary>
    internal static string Rename( Book book, string path, string name )
    {
        _ = Package( book );
        RequireChangeable( book, path );
        if ( !string.Equals( Path.GetExtension( name ), Path.GetExtension( path ), StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.KeepTheFileExtension, Path.GetExtension( path ) ) );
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
    public static void Remove( Book book, string path )
    {
        var package = Package( book );
        RequireChangeable( book, path );
        if ( EpubNavigationFiles.NavigationPath( book ) == path )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheNavigationDocumentCannotBeRemoved, path ) );
        }

        if ( book.Documents.Count == 1 && book.Documents[ 0 ].Path == path )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheOnlyDocumentCannotBeRemoved, path ) );
        }

        var references = References( book ).Where( reference => reference.Target == path && reference.From != path && reference.From != book.PackagePath ).ToArray();
        if ( references.Length > 0 )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheFileIsStillReferenced, path, references.Length, references[ 0 ].From ) );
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
        var entry = SpineEntry( book, package, path ) ?? throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentIsNotInTheSpine, path ) );
        var spine = Section( package, EpubElements.Spine ).Elements( entry.Name ).ToList();
        var index = spine.IndexOf( entry ) + offset;
        if ( offset == 0 || index < 0 || index >= spine.Count )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentCannotMoveFurther, path ) );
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

    private static XDocument Package( Book book ) => book is { IsEpub: true, PackagePath: not null } ? PackageDocument.Read( book ) : throw new InvalidDataException( EpubNavigationErrors.OpenAnEPUBRevisionToChangeItsFiles );

    private static XElement Section( XDocument package, string name ) => package.Root?.Elements().FirstOrDefault( element => element.Name.LocalName == name )
        ?? throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.ThePackageHasNoSection, name ) );

    private static void RequireChangeable( Book book, string path )
    {
        if ( !book.Resources.ContainsKey( path ) )
        {
            throw new InvalidDataException( ErrorText.Format( BookModelErrors.ResourceNoLongerExists, path ) );
        }

        if ( path == book.PackagePath || path == EpubFormat.MimetypePath || path.StartsWith( EpubFormat.ContainerDirectory, StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheFileBelongsToTheContainer, path ) );
        }
    }

    /// <summary>A new file in <paramref name="folder"/> named <paramref name="name"/> that no existing file uses, ignoring case.</summary>
    private static string NewPath( Book book, string folder, string name )
    {
        name = name.Trim();
        if ( !FileName().IsMatch( name ) )
        {
            throw new InvalidDataException( EpubNavigationErrors.EnterAFileName );
        }

        var path = folder + name;
        return book.Resources.Keys.Any( existing => existing.Equals( path, StringComparison.OrdinalIgnoreCase ) )
            ? throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.AFileWithThatNameExists, path ) )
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

    private static IEnumerable<( int Start, int Length, string Value )> CssValues( string source ) => CssUrl().Matches( source )
        .Concat( CssImport().Matches( source ) )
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
