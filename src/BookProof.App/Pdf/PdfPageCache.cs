using System.Runtime.InteropServices;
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
    private readonly Func<ImmutableArray<byte>, int, byte[]> _render;
    private readonly int _maxPages;
    private readonly long _maxBytes;
    private readonly Dictionary<int, ( byte[] Bytes, LinkedListNode<int> Node )> _cache = [];
    private readonly LinkedList<int> _recent = [];
    private readonly Dictionary<int, Task<byte[]>> _pending = [];
    private readonly SemaphoreSlim _workers;
    private ImmutableArray<byte> _source;
    private CancellationTokenSource _queuedRenders = new();
    private int _epoch;
    private bool _disposed;

    internal int CachedPages => _cache.Count;

    internal long CachedBytes { get; private set; }

    internal int PendingPages => _pending.Count;

    internal PdfPageCache( Func<ImmutableArray<byte>, int, byte[]>? render = null, int maxPages = DefaultPageLimit, long maxBytes = DefaultByteLimit,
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

    internal void Bind( ImmutableArray<byte> source )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( source == _source )
            return;
        RetireSource();
        _queuedRenders = new();
        _source = source;
    }

    internal Task<byte[]> GetAsync( int page )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( page < 1 )
        {
            throw new ArgumentOutOfRangeException( nameof( page ) );
        }

        var source = _source.IsDefault
            ? throw new InvalidOperationException( UiText.NoPDFIsBoundToTheRenderer ) : _source;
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
        _ = RenderAsync( source, page, _epoch, _queuedRenders.Token, completion );
        return completion.Task;
    }

    private async Task RenderAsync( ImmutableArray<byte> source, int page, int epoch, CancellationToken cancellationToken, TaskCompletionSource<byte[]> completion )
    {
        try
        {
            byte[] png;
            await _workers.WaitAsync( cancellationToken );
            try
            {
                png = await Task.Run( () => _render( source, page ), cancellationToken );
            }
            finally
            {
                _workers.Release();
            }
            if ( !_disposed && epoch == _epoch && source == _source && png.LongLength <= _maxBytes )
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
        catch ( OperationCanceledException ) when ( cancellationToken.IsCancellationRequested )
        {
            completion.TrySetCanceled( cancellationToken );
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

    private static byte[] RenderPage( ImmutableArray<byte> source, int page, int previewDpi )
    {
        using var stream = new MemoryStream( ImmutableCollectionsMarshal.AsArray( source )!, writable: false );
        using var bitmap = PDFtoImage.Conversion.ToImage( stream, page: page - 1, options: new PDFtoImage.RenderOptions( Dpi: previewDpi ) );
        using var encoded = bitmap.Encode( SKEncodedImageFormat.Png, quality: LosslessPngQuality );
        return encoded.ToArray();
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        RetireSource();
    }

    private void RetireSource()
    {
        _epoch ++;
        _queuedRenders.Cancel();
        _queuedRenders.Dispose();
        _source = default;
        _cache.Clear();
        _recent.Clear();
        _pending.Clear();
        CachedBytes = 0;
    }
}
