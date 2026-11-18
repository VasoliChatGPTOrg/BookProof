using System.Text;
using System.Xml.Linq;

namespace BookProof.Core;

public enum ResourceGroup
{
    Text, Styles, Images, Fonts, Package, Other
}

public sealed record BookResource( string Path, ResourceGroup Group, string MediaType, long ByteLength, int? SpineIndex, bool IsText, bool IsContent );

public sealed partial class Book
{
    public IEnumerable<string> StylesheetPaths => Resources.Keys.Where( path => path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) );

    public IReadOnlyList<BookResource> GetResourceCatalog()
    {
        var mediaTypes = new Dictionary<string, string>( StringComparer.Ordinal );
        if ( PackagePath is not null && Resources.TryGetValue( PackagePath, out var package ) )
        {
            foreach ( var item in EpubFormat.PackageChildren( ReadXml( package ), EpubElements.Manifest ) )
            {
                var href = ( string? ) item.Attribute( MarkupAttributes.Href );
                var type = ( string? ) item.Attribute( MarkupAttributes.MediaType );
                if ( string.IsNullOrWhiteSpace( href ) || string.IsNullOrWhiteSpace( type ) || IsRemote( href ) )
                    continue;
                try
                {
                    mediaTypes.TryAdd( ResolvePath( PackagePath, href ), type );
                }
                catch ( InvalidDataException )
                { /* Invalid manifest paths never become filesystem accesses. */
                }
            }
        }

        var content = AllDocuments.ToDictionary( d => d.Path, StringComparer.Ordinal );
        var order = Documents.Select( ( d, i ) => ( d.Path, Index: i + 1 ) ).ToDictionary( d => d.Path, d => d.Index, StringComparer.Ordinal );
        return Resources
            .Select( resource =>
        {
            var path = resource.Key;
            var extension = System.IO.Path.GetExtension( path ).ToLowerInvariant();
            var media = mediaTypes.GetValueOrDefault( path ) ?? ( extension switch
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
            var isContent = content.TryGetValue( path, out var document );
            var group = isContent ? ResourceGroup.Text : media == EpubFormat.Css ? ResourceGroup.Styles :
                media.StartsWith( "image/", StringComparison.OrdinalIgnoreCase ) ? ResourceGroup.Images :
                media.StartsWith( "font/", StringComparison.OrdinalIgnoreCase ) || media.Contains( "font", StringComparison.OrdinalIgnoreCase ) ? ResourceGroup.Fonts :
                path == PackagePath || path == EpubFormat.MimetypePath || path.StartsWith( "META-INF/", StringComparison.Ordinal ) || extension is ".opf" or ".ncx" or ".xml" ? ResourceGroup.Package : ResourceGroup.Other;
            var length = document?.Dirty == true ? Encoding.UTF8.GetByteCount( document.Serialize() ) : resource.Value.Length;
            var isText = isContent || media.StartsWith( "text/", StringComparison.OrdinalIgnoreCase ) || media.EndsWith( "+xml", StringComparison.OrdinalIgnoreCase ) || media == "application/xml";
            return new BookResource( path, group, media, length, order.TryGetValue( path, out var index ) ? index : null, isText, isContent );
        } )
            .OrderBy( r => r.Group )
            .ThenBy( r => r.SpineIndex ?? int.MaxValue )
            .ThenBy( r => r.Path, StringComparer.Ordinal )
            .ToArray();
    }
}
