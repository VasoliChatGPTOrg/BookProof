using System.Text;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public enum ResourceGroup
{
    Text, Styles, Images, Fonts, Package, Other
}

public sealed record BookResource( string Path, ResourceGroup Group, string MediaType, long ByteLength, int? SpineIndex, bool IsText, bool IsContent )
{
    public bool IsSvg => MediaType == EpubFormat.Svg;
}

public sealed partial class Book
{
    public IEnumerable<string> StylesheetPaths => Resources.Keys.Where( path => path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) );

    public bool CanEditSource( string path ) => FindResource( path ) is { } resource && ( resource.IsContent || IsEpub && resource.IsText );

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
        FindResource( path ) ?? throw new KeyNotFoundException( ErrorText.Format( BookModelErrors.ResourceNoLongerExists, path ) );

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
        var extension = Path.GetExtension( path ).ToLowerInvariant();
        var media = manifestType ?? EpubFormat.MediaTypeFor( extension );
        var isContent = document is not null;
        var group = isContent ? ResourceGroup.Text : media == EpubFormat.Css ? ResourceGroup.Styles :
            media.StartsWith( EpubFormat.ImageMediaPrefix, StringComparison.OrdinalIgnoreCase ) ? ResourceGroup.Images :
            media.StartsWith( EpubFormat.FontMediaPrefix, StringComparison.OrdinalIgnoreCase ) || media.Contains( "font", StringComparison.OrdinalIgnoreCase ) ? ResourceGroup.Fonts :
            path == PackagePath || path == EpubFormat.MimetypePath || path.StartsWith( EpubFormat.ContainerDirectory, StringComparison.Ordinal ) || EpubFormat.IsPackageDocument( extension ) ? ResourceGroup.Package : ResourceGroup.Other;
        var length = document?.Dirty == true ? Encoding.UTF8.GetByteCount( document.Serialize() ) : storedLength;
        var isText = isContent || EpubFormat.IsTextMediaType( media );
        return new BookResource( path, group, media, length, spineIndex, isText, isContent );
    }
}
