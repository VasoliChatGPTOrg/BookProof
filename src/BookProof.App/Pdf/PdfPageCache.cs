using System.Runtime.InteropServices;
using SkiaSharp;

namespace Vipl.BookProof.App.Pdf;

/// <summary>
/// UI-owned bounded LRU; native rendering runs on workers and never owns controls. Retiring a source cancels its
/// queued and in-flight requests at once. A native render that already started cannot be interrupted, so it keeps
/// its worker slot until it returns and its late result is discarded.
/// </summary>
internal sealed class PdfPageCache : IDisposable
{
    private const int LosslessPngQuality = 100;
    private readonly Func<ImmutableArray<byte>, int, byte[]> _render;
    private readonly int _maxPages;
    private readonly long _maxBytes;
    private readonly Dictionary<int, ( byte[] Bytes, LinkedListNode<int> Node )> _cache = [];
    private readonly LinkedList<int> _recent = [];
    private readonly Dictionary<int, Task<byte[]>> _pending = [];
    private readonly WorkerSlots _workers;
    private ImmutableArray<byte> _source;
    private CancellationTokenSource _queuedRenders = new();
    private int _epoch;
    private bool _disposed;

    internal int CachedPages => _cache.Count;

    internal long CachedBytes { get; private set; }

    internal int PendingPages => _pending.Count;

    internal PdfPageCache( PdfCacheOptions options, Func<ImmutableArray<byte>, int, byte[]>? render = null )
    {
        _render = render ?? ( ( source, page ) => RenderPage( source, page, options.PreviewDpi ) );
        _maxPages = options.CachedPages;
        _maxBytes = options.CacheBytes;
        _workers = new( options.ConcurrentRenders );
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
        ArgumentOutOfRangeException.ThrowIfLessThan( page, 1 );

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
        _ = RenderAsync( source, page, _epoch, completion, _queuedRenders.Token );
        return completion.Task;
    }

    private async Task RenderAsync( ImmutableArray<byte> source, int page, int epoch, TaskCompletionSource<byte[]> completion, CancellationToken cancellationToken )
    {
        try
        {
            var rendering = RenderInSlotAsync( source, page, cancellationToken );
            _ = rendering.ContinueWith( ObserveAbandonedFailure, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default );
            var png = await rendering.WaitAsync( cancellationToken ).ConfigureAwait(false);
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

    /// <summary>Holds a worker slot until the native render really ends, even when its caller stopped waiting.</summary>
    private async Task<byte[]> RenderInSlotAsync( ImmutableArray<byte> source, int page, CancellationToken cancellationToken )
    {
        using var worker = await _workers.EnterAsync( cancellationToken ).ConfigureAwait(false);
        return await Task.Run( () => _render( source, page ), cancellationToken ).ConfigureAwait(false);
    }

    /// <summary>Observes the failure of a render whose caller stopped waiting for it.</summary>
    private static void ObserveAbandonedFailure( Task rendering ) => _ = rendering.Exception;

    private static byte[] RenderPage( ImmutableArray<byte> source, int page, int previewDpi )
    {
        using var stream = new MemoryStream( ImmutableCollectionsMarshal.AsArray( source )!, writable: false );
        using var bitmap = PdfRasterizer.RenderPage( stream, page - 1, previewDpi );
        using var encoded = bitmap.Encode( SKEncodedImageFormat.Png, quality: LosslessPngQuality );
        return encoded.ToArray();
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        RetireSource();
        _workers.Dispose();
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
