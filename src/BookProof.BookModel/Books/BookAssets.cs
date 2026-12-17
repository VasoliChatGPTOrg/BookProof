using Vipl.BookProof.BookModel.Localization;
using System.Text;
using System.Xml.Linq;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// One owner for registering generated resources without changing existing manifest identities. A feature that keeps
/// its own catalog or stylesheet in the book finds a free path, writes the resource and registers it here.
/// </summary>
public static class BookAssets
{
    public static bool IsRegistered( Book book, string path ) => ManifestPaths( book ).Contains( path, StringComparer.Ordinal );

    /// <summary>Resolved local paths reserved by the manifest, including resources missing from the archive.</summary>
    public static IEnumerable<string> ManifestPaths( Book book ) => Items( book ).Select( item => Target( book, item ) ).OfType<string>();

    /// <summary>A path next to the package for <paramref name="stem"/> that no resource has yet.</summary>
    public static string AvailablePath( Book book, string stem, string extension )
    {
        var package = book.PackagePath!;
        var directory = package.Contains( '/' ) ? package[ .. ( package.LastIndexOf( '/' ) + 1 ) ] : "";
        var path = directory + stem + extension;
        var suffix = 1;
        while ( book.Resources.ContainsKey( path ) )
        {
            path = directory + stem + "-" + suffix ++ + extension;
        }

        return path;
    }

    /// <summary>Lists the resource in the manifest once, under an identity derived from <paramref name="idStem"/>.</summary>
    public static void Register( Book book, string path, string mediaType, string idStem )
    {
        if ( !book.IsEpub || book.PackagePath is not { } packagePath || !book.Resources.ContainsKey( path ) || Book.NormalizePath( path ) != path )
        {
            throw new InvalidDataException( BookModelErrors.ResourceCannotBeRegistered );
        }
        var package = Book.ReadXml( book.Resources[ packagePath ] );
        var root = package.Root ?? throw new InvalidDataException( BookModelErrors.ResourceCannotBeRegistered );
        var manifest = root.Element( root.Name.Namespace + EpubElements.Manifest )
            ?? throw new InvalidDataException( BookModelErrors.ResourceCannotBeRegistered );
        var items = manifest.Elements().ToArray();
        var existing = items.Where( item => Target( book, item ) == path ).ToArray();
        if ( existing.Length > 0 )
        {
            if ( existing.Length != 1 || !StringComparer.OrdinalIgnoreCase.Equals( ( string? ) existing[ 0 ].Attribute( MarkupAttributes.MediaType ), mediaType ) )
            {
                throw new InvalidDataException( BookModelErrors.ResourceManifestConflict );
            }
            return;
        }
        var id = idStem;
        var suffix = 1;
        var ids = package.Descendants().Attributes( MarkupAttributes.Id ).Select( attribute => attribute.Value ).ToHashSet( StringComparer.Ordinal );
        while ( ids.Contains( id ) )
        {
            id = idStem + "-" + suffix ++;
        }
        manifest.Add( new XElement( manifest.Name.Namespace + EpubElements.Item,
            new XAttribute( MarkupAttributes.Id, id ),
            new XAttribute( MarkupAttributes.Href, SourceNavigation.Relative( packagePath, path ) ),
            new XAttribute( MarkupAttributes.MediaType, mediaType ) ) );
        book.Resources[ packagePath ] = [ .. Encoding.UTF8.GetBytes( package.ToString( SaveOptions.DisableFormatting ) ) ];
    }

    /// <summary>The book's JSON resources that start with <paramref name="header"/>, in path order.</summary>
    public static IEnumerable<( string Path, ImmutableArray<byte> Bytes )> JsonCatalogs( Book book, string header )
    {
        var prefix = Encoding.UTF8.GetBytes( header );
        return book.Resources
            .Where( pair => pair.Key.EndsWith( EpubFormat.JsonExtension, StringComparison.Ordinal ) && pair.Value.AsSpan().StartsWith( prefix ) )
            .OrderBy( pair => pair.Key, StringComparer.Ordinal )
            .Select( pair => ( pair.Key, pair.Value ) );
    }

    private static IEnumerable<XElement> Items( Book book ) => book.PackagePath is { } path
        ? EpubFormat.PackageChildren( Book.ReadXml( book.Resources[ path ] ), EpubElements.Manifest ) : [];

    private static string? Target( Book book, XElement item )
    {
        var href = ( string? ) item.Attribute( MarkupAttributes.Href );
        if ( string.IsNullOrWhiteSpace( href ) || Book.IsRemote( href ) )
            return null;
        try
        {
            return Book.ResolvePath( book.PackagePath!, href );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
