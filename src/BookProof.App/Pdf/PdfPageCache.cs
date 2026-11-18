using SkiaSharp;

namespace BookProof.App.Pdf;

/// <summary>UI-owned bounded LRU; native rendering runs on workers and never owns controls.</summary>
internal sealed class PdfPageCache : IDisposable
{
    private const int DefaultConcurrentRenders = 2;
    private const int DefaultPageLimit = 4;
    private const long DefaultByteLimit = 48L * 1024 * 1024;
    private const int DefaultPreviewDpi = 110;
    private const int LosslessPngQuality = 100;
    private readonly Func<byte[], int, byte[]> _render;
    private readonly int _maxPages;
    private readonly long _maxBytes;
    private readonly Dictionary<int, ( byte[] Bytes, LinkedListNode<int> Node )> _cache = [];
    private readonly LinkedList<int> _recent = [];
    private readonly Dictionary<int, Task<byte[]>> _pending = [];
    private readonly SemaphoreSlim _workers;
    private byte[]? _source;
    private int _epoch;
    private bool _disposed;

    internal int CachedPages => _cache.Count;

    internal long CachedBytes { get; private set; }

    internal int PendingPages => _pending.Count;

    internal PdfPageCache( Func<byte[], int, byte[]>? render = null, int maxPages = DefaultPageLimit, long maxBytes = DefaultByteLimit,
        int previewDpi = DefaultPreviewDpi, int concurrentRenders = DefaultConcurrentRenders )
    {
        if ( maxPages < 1 || maxBytes < 1 || previewDpi < 1 || concurrentRenders < 1 )
        {
            throw new ArgumentOutOfRangeException( nameof( maxPages ) );
        }

        _render = render ?? ( ( source, page ) => RenderPage( source, page, previewDpi ) );
        _maxPages = maxPages;
        _maxBytes = maxBytes;
        _workers = new( concurrentRenders, concurrentRenders );
    }

    internal PdfPageCache( PdfCacheOptions options ) : this( maxPages: options.CachedPages, maxBytes: options.CacheBytes, previewDpi: options.PreviewDpi, concurrentRenders: options.ConcurrentRenders )
    {
    }

    internal void Bind( byte[]? source )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( ReferenceEquals( source, _source ) )
            return;
        _source = source;
        _epoch ++;
        _pending.Clear();
        _cache.Clear();
        _recent.Clear();
        CachedBytes = 0;
    }

    internal Task<byte[]> GetAsync( int page )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( page < 1 )
        {
            throw new ArgumentOutOfRangeException( nameof( page ) );
        }

        var source = _source ?? throw new InvalidOperationException( UiText.NoPDFIsBoundToTheRenderer );
        if ( _cache.TryGetValue( page, out var cached ) )
        {
            _recent.Remove( cached.Node );
            _recent.AddFirst( cached.Node );
            return Task.FromResult( cached.Bytes );
        }
        if ( _pending.TryGetValue( page, out var pending ) )
            return pending;
        var completion = new TaskCompletionSource<byte[]>( TaskCreationOptions.RunContinuationsAsynchronously );
        _pending[ page ] = completion.Task;
        _ = RenderAsync( source, page, _epoch, completion );
        return completion.Task;
    }

    private async Task RenderAsync( byte[] source, int page, int epoch, TaskCompletionSource<byte[]> completion )
    {
        try
        {
            byte[] png;
            await _workers.WaitAsync();
            try
            {
                png = await Task.Run( () => _render( source, page ) );
            }
            finally
            {
                _workers.Release();
            }
            if ( !_disposed && epoch == _epoch && ReferenceEquals( source, _source ) && png.LongLength <= _maxBytes )
            {
                while ( _cache.Count >= _maxPages || CachedBytes + png.LongLength > _maxBytes )
                {
                    var last = _recent.Last!;
                    CachedBytes -= _cache[ last.Value ].Bytes.LongLength;
                    _cache.Remove( last.Value );
                    _recent.RemoveLast();
                }
                _cache[ page ] = ( png, _recent.AddFirst( page ) );
                CachedBytes += png.LongLength;
            }
            completion.TrySetResult( png );
        }
        catch ( Exception ex )
        {
            completion.TrySetException( ex );
        }
        finally
        {
            if ( epoch == _epoch )
            {
                _pending.Remove( page );
            }
        }
    }

    private static byte[] RenderPage( byte[] source, int page, int previewDpi )
    {
        using var stream = new MemoryStream( source );
        using var bitmap = PDFtoImage.Conversion.ToImage( stream, page: page - 1, options: new PDFtoImage.RenderOptions( Dpi: previewDpi ) );
        using var encoded = bitmap.Encode( SKEncodedImageFormat.Png, quality: LosslessPngQuality );
        return encoded.ToArray();
    }

    public void Dispose()
    {
        _disposed = true;
        _epoch ++;
        _source = null;
        _cache.Clear();
        _recent.Clear();
        _pending.Clear();
        CachedBytes = 0;
    }
}
