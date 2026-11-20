using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;

namespace BookProof.App.Documents.Images;

/// <summary>Owns decoded images for one rendered Design document.</summary>
internal sealed class DesignImages( Book? book, string documentPath ) : IDisposable
{
    private readonly Dictionary<string, Task<Bitmap?>> _images = new( StringComparer.Ordinal );
    private readonly List<Bitmap> _owned = [];
    private bool _disposed;

    internal Task<Bitmap?> FindAsync( string source )
    {
        if ( _disposed || book is null || string.IsNullOrWhiteSpace( source ) || Uri.TryCreate( source, UriKind.Absolute, out _ ) || Book.IsRemote( source ) )
            return Task.FromResult<Bitmap?>( null );
        try
        {
            var path = Book.ResolvePath( documentPath, source );
            if ( !_images.TryGetValue( path, out var image ) )
            {
                image = book.FindResource( path )?.Group == ResourceGroup.Images && book.Resources.TryGetValue( path, out var bytes )
                    ? DecodeAsync( bytes ) : Task.FromResult<Bitmap?>( null );
                _images.Add( path, image );
            }
            return image;
        }
        catch ( InvalidDataException )
        {
            return Task.FromResult<Bitmap?>( null );
        }
    }

    private async Task<Bitmap?> DecodeAsync( ImmutableArray<byte> bytes )
    {
        var image = await Task.Run( () => Decode( bytes ) );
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
