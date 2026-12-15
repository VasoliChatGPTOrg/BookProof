using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.UI.Controls;

/// <summary>The bitmap decoder shared by document images, resource previews and the print cover picker.</summary>
public static class DisplayImage
{
    /// <summary>Decodes committed image bytes for display, or returns null when they are not a readable image.</summary>
    public static Bitmap? Decode( ImmutableArray<byte> bytes )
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
}
