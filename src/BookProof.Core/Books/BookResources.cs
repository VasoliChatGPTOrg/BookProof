using System.Text;

namespace BookProof.Core;

public enum ResourceGroup
{
    Text, Styles, Images, Fonts, Package, Other
}

public sealed record BookResource( string Path, ResourceGroup Group, string MediaType, long ByteLength, int? SpineIndex, bool IsText, bool IsContent );

public sealed partial class Book
{
    public IEnumerable<string> StylesheetPaths => Resources.Keys.Where( path => path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) );

    private sealed record ManifestCatalog( string Path, ImmutableArray<byte> Package, ImmutableDictionary<string, string> Types );

    private ManifestCatalog? _manifestCatalog;

    public BookResource? FindResource( string? path )
    {
        if ( path is null || !Resources.TryGetValue( path, out var bytes ) )
            return null;

        var document = FindDocument( path );
        var index = document is null ? - 1 : _documents.IndexOf( document );
        return DescribeResource( path, bytes.Length, document, index < 0 ? null : index + 1, ManifestTypes().GetValueOrDefault( path ) );
    }

    public BookResource GetResource( string path ) =>
        FindResource( path ) ?? throw new KeyNotFoundException( ErrorText.Format( ErrorText.ResourceNoLongerExists, path ) );

    public IReadOnlyList<BookResource> GetResourceCatalog()
    {
        var mediaTypes = ManifestTypes();
        var content = AllDocuments.ToDictionary( d => d.Path, StringComparer.Ordinal );
        var order = Documents.Select( ( d, i ) => ( d.Path, Index: i + 1 ) ).ToDictionary( d => d.Path, d => d.Index, StringComparer.Ordinal );
        return Resources
            .Select( resource => DescribeResource( resource.Key,
                resource.Value.Length,
                content.GetValueOrDefault( resource.Key ),
                order.TryGetValue( resource.Key, out var index ) ? index : null,
                mediaTypes.GetValueOrDefault( resource.Key ) ) )
            .OrderBy( r => r.Group )
            .ThenBy( r => r.SpineIndex ?? int.MaxValue )
            .ThenBy( r => r.Path, StringComparer.Ordinal )
            .ToArray();
    }

    private ImmutableDictionary<string, string> ManifestTypes()
    {
        if ( PackagePath is not { } path || !Resources.TryGetValue( path, out var package ) )
            return ImmutableDictionary<string, string>.Empty;
        if ( _manifestCatalog is { } cached && cached.Path == path && cached.Package == package )
            return cached.Types;

        var mediaTypes = ImmutableDictionary.CreateBuilder<string, string>( StringComparer.Ordinal );
        foreach ( var item in EpubFormat.PackageChildren( ReadXml( package ), EpubElements.Manifest ) )
        {
            var href = ( string? ) item.Attribute( MarkupAttributes.Href );
            var type = ( string? ) item.Attribute( MarkupAttributes.MediaType );
            if ( string.IsNullOrWhiteSpace( href ) || string.IsNullOrWhiteSpace( type ) || IsRemote( href ) )
                continue;
            try
            {
                mediaTypes.TryAdd( ResolvePath( path, href ), type );
            }
            catch ( InvalidDataException )
            {
                // Ignore malformed or escaping manifest paths.
            }
        }
        var types = mediaTypes.ToImmutable();
        _manifestCatalog = new( path, package, types );
        return types;
    }

    private BookResource DescribeResource( string path, long storedLength, ContentDocument? document, int? spineIndex, string? manifestType )
    {
        var extension = System.IO.Path.GetExtension( path ).ToLowerInvariant();
        var media = manifestType ?? ( extension switch
        {
            ".html" or ".htm" => EpubFormat.Html,
            ".xhtml" => EpubFormat.Xhtml,
            EpubFormat.CssExtension => EpubFormat.Css,
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".ttf" => "font/ttf",
            ".otf" => "font/otf",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".opf" => "application/oebps-package+xml",
            ".ncx" => "application/x-dtbncx+xml",
            ".xml" => "application/xml",
            _ => "application/octet-stream"
        } );
        var isContent = document is not null;
        var group = isContent ? ResourceGroup.Text : media == EpubFormat.Css ? ResourceGroup.Styles :
            media.StartsWith( "image/", StringComparison.OrdinalIgnoreCase ) ? ResourceGroup.Images :
            media.StartsWith( "font/", StringComparison.OrdinalIgnoreCase ) || media.Contains( "font", StringComparison.OrdinalIgnoreCase ) ? ResourceGroup.Fonts :
            path == PackagePath || path == EpubFormat.MimetypePath || path.StartsWith( "META-INF/", StringComparison.Ordinal ) || extension is ".opf" or ".ncx" or ".xml" ? ResourceGroup.Package : ResourceGroup.Other;
        var length = document?.Dirty == true ? Encoding.UTF8.GetByteCount( document.Serialize() ) : storedLength;
        var isText = isContent || media.StartsWith( "text/", StringComparison.OrdinalIgnoreCase ) || media.EndsWith( "+xml", StringComparison.OrdinalIgnoreCase ) || media == "application/xml";
        return new BookResource( path, group, media, length, spineIndex, isText, isContent );
    }
}
