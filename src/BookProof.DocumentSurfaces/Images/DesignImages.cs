using Avalonia.Media.Imaging;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Owns decoded images for one rendered Design document.</summary>
public sealed class DesignImages( Book? book, string documentPath ) : IDisposable
{
    private readonly Dictionary<( string Key, double Scale ), Task<Bitmap?>> _images = [];
    private ImmutableDictionary<string, ImmutableArray<byte>>? _resources;
    private readonly List<Bitmap> _owned = [];
    private bool _disposed;

    public Task<Bitmap?> FindAsync( string source, double zoom = 1 )
    {
        if ( _disposed || book is null || string.IsNullOrWhiteSpace( source ) || Uri.TryCreate( source, UriKind.Absolute, out _ ) || Book.IsRemote( source ) )
            return Task.FromResult<Bitmap?>( null );
        try
        {
            var path = Book.ResolvePath( documentPath, source );
            if ( book.FindResource( path ) is not { Group: ResourceGroup.Images } resource || !book.Resources.TryGetValue( path, out var bytes ) )
                return Task.FromResult<Bitmap?>( null );
            if ( !resource.IsSvg )
                return Get( path, 1, () => DisplayImage.Decode( bytes ) );
            if ( bytes.Length > BookSvg.MaximumXmlCharacters * 4 )
                return Task.FromResult<Bitmap?>( null );
            var hash = source.IndexOf( '#' );
            var fragment = hash < 0 ? null : Uri.UnescapeDataString( source[ ( hash + 1 ) .. ] );
            return FindSvg( source, Book.Decode( bytes ), path, fragment, zoom );
        }
        catch ( InvalidDataException )
        {
            return Task.FromResult<Bitmap?>( null );
        }
    }

    public Task<Bitmap?> FindInlineSvgAsync( string markup, double zoom ) => FindSvg( markup, markup, documentPath, null, zoom );

    private Task<Bitmap?> FindSvg( string key, string markup, string path, string? fragment, double zoom )
    {
        if ( _disposed )
            return Task.FromResult<Bitmap?>( null );
        var resources = _resources ??= book?.Resources.ToImmutableDictionary( StringComparer.Ordinal ) ?? ImmutableDictionary<string, ImmutableArray<byte>>.Empty;
        const double maximumScale = 8;
        var scale = Math.Clamp( zoom, .1, maximumScale );
        return Get( key, scale, () => BookSvg.Render( markup, path, fragment, resources, scale ) );
    }

    private Task<Bitmap?> Get( string key, double scale, Func<Bitmap?> decode )
    {
        if ( _images.TryGetValue( ( key, scale ), out var image ) )
            return image;
        image = DecodeAsync( decode );
        _images.Add( ( key, scale ), image );
        return image;
    }

    private async Task<Bitmap?> DecodeAsync( Func<Bitmap?> decode )
    {
        var image = await Task.Run( decode );
        if ( image is null )
            return null;
        if ( _disposed )
        {
            image.Dispose();
            return null;
        }
        _owned.Add( image );
        return image;
    }

    public void Dispose()
    {
        _disposed = true;
        foreach ( var image in _owned )
        {
            image.Dispose();
        }
        _owned.Clear();
        _images.Clear();
    }
}
