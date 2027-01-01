namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The images of the units of one print PDF (#446, #591): at the preview's own resolution, which the thumbnails and every
/// ordinary scale share, and at one sharper resolution for a stage zoomed beyond it. Each resolution has its own bounded
/// cache under the preview's limits; a sharper resolution replaces the one before it, and binding another PDF retires both,
/// so an image of a print or resolution no longer shown is never handed out.
/// </summary>
internal sealed class PrintPreviewImages( PrintPreviewOptions options ) : IDisposable
{
    private readonly PdfPageCache _ordinary = new( options.Cache );
    private PdfPageCache? _sharp;
    private int _sharpDpi;
    private bool _disposed;

    /// <summary>The resolution of the ordinary images and thumbnails.</summary>
    private int PreviewDpi => options.PreviewDpi;

    /// <summary>The PDF the images are rendered from.</summary>
    private ImmutableArray<byte> Bound { get; set; }

    /// <summary>Renders from another PDF from now on; returns whether it was another one.</summary>
    internal bool Bind( ImmutableArray<byte> pdf )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( pdf == Bound )
            return false;

        Bound = pdf;
        RetireSharp();
        if ( !pdf.IsDefaultOrEmpty )
        {
            _ordinary.Bind( pdf );
        }

        return true;
    }

    /// <summary>The image of a one-based unit at a resolution: the ordinary one, or the sharper one, which replaces any other sharper resolution.</summary>
    internal Task<byte[]> GetAsync( int unit, int dpi, CancellationToken ct )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( dpi <= PreviewDpi )
            return _ordinary.GetAsync( unit, ct );

        if ( _sharp is not null && _sharpDpi == dpi )
            return _sharp.GetAsync( unit, ct );

        RetireSharp();
        _sharp = new( options.CacheAt( dpi ) );
        _sharp.Bind( Bound );
        _sharpDpi = dpi;
        return _sharp.GetAsync( unit, ct );
    }

    public void Dispose()
    {
        if ( _disposed )
            return;

        _disposed = true;
        RetireSharp();
        _ordinary.Dispose();
    }

    private void RetireSharp()
    {
        _sharp?.Dispose();
        _sharp = null;
        _sharpDpi = 0;
    }
}
