using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Documents.Images;

/// <summary>Owns decoded images for one rendered Design document.</summary>
internal sealed class DesignImages( Book? book, string documentPath ) : IDisposable
{
    private readonly Dictionary<( string Key, double Scale ), Task<Bitmap?>> _images = [];
    private ImmutableDictionary<string, ImmutableArray<byte>>? _resources;
    private readonly List<Bitmap> _owned = [];
    private bool _disposed;

    internal Task<Bitmap?> FindAsync( string source, double zoom = 1 )
    {
        if ( _disposed || book is null || string.IsNullOrWhiteSpace( source ) || Uri.TryCreate( source, UriKind.Absolute, out _ ) || Book.IsRemote( source ) )
            return Task.FromResult<Bitmap?>( null );
        try
        {
            var path = Book.ResolvePath( documentPath, source );
            if ( book.FindResource( path ) is not { Group: ResourceGroup.Images } resource || !book.Resources.TryGetValue( path, out var bytes ) )
                return Task.FromResult<Bitmap?>( null );
            if ( !resource.IsSvg )
                return Get( path, 1, () => Decode( bytes ) );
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

    internal Task<Bitmap?> FindInlineSvgAsync( string markup, double zoom ) => FindSvg( markup, markup, documentPath, null, zoom );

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
        if ( !_images.TryGetValue( ( key, scale ), out var image ) )
        {
            image = DecodeAsync( decode );
            _images.Add( ( key, scale ), image );
        }
        return image;
    }

    private async Task<Bitmap?> DecodeAsync( Func<Bitmap?> decode )
    {
        var image = await Task.Run( decode ).ConfigureAwait(false);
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

    /// <summary>Decodes committed image bytes for display, or returns null when they are not a readable image.</summary>
    internal static Bitmap? Decode( ImmutableArray<byte> bytes )
    {
        using var input = new MemoryStream( ImmutableCollectionsMarshal.AsArray( bytes )!, writable: false );
        try
        {
            return new Bitmap( input );
        }
        catch ( Exception error ) when ( error is ArgumentException or InvalidOperationException or IOException or NotSupportedException )
        {
            return null;
        }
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
