
namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// UI-owned bounded LRU; native rendering runs on workers and never owns controls. Retiring a source cancels its
/// queued and in-flight requests at once. A native render that already started cannot be interrupted, so it keeps
/// its worker slot until it returns and its late result is discarded.
/// </summary>
public sealed class PdfPageCache : IDisposable
{
    private readonly Func<ImmutableArray<byte>, int, byte[]> _render;
    private readonly int _maxPages;
    private readonly long _maxBytes;
    private readonly Dictionary<int, ( byte[] Bytes, LinkedListNode<int> Node )> _cache = [];
    private readonly LinkedList<int> _recent = [];

    private sealed class PageRequest( CancellationToken source ) : IDisposable
    {
        internal CancellationTokenSource Lifetime { get; } = CancellationTokenSource.CreateLinkedTokenSource( source );
        internal TaskCompletionSource<byte[]> Completion { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal int Readers { get; set; }

        public void Dispose() => Lifetime.Dispose();
    }

    private readonly Dictionary<int, PageRequest> _pending = [];
    private readonly WorkerSlots _workers;
    private ImmutableArray<byte> _source;
    private CancellationTokenSource _queuedRenders = new();
    private int _epoch;
    private bool _disposed;

    public int CachedPages => _cache.Count;

    public long CachedBytes { get; private set; }

    public int PendingPages => _pending.Count;

    public PdfPageCache( PdfCacheOptions options, Func<ImmutableArray<byte>, int, byte[]>? render = null )
    {
        _render = render ?? ( ( source, page ) => RenderPage( source, page, options.PreviewDpi ) );
        _maxPages = options.CachedPages;
        _maxBytes = options.CacheBytes;
        _workers = new( options.ConcurrentRenders );
    }

    public void Bind( ImmutableArray<byte> source )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        if ( source == _source )
            return;
        RetireSource();
        _queuedRenders = new();
        _source = source;
    }

    public Task<byte[]> GetAsync( int page, CancellationToken cancellationToken = default )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        ArgumentOutOfRangeException.ThrowIfLessThan( page, 1 );

        if ( cancellationToken.IsCancellationRequested )
            return Task.FromCanceled<byte[]>( cancellationToken );
        var source = _source.IsDefault
            ? throw new InvalidOperationException( PdfEvidenceText.NoPDFIsBoundToTheRenderer ) : _source;
        if ( _cache.TryGetValue( page, out var cached ) )
        {
            _recent.Remove( cached.Node );
            _recent.AddFirst( cached.Node );
            return Task.FromResult( cached.Bytes );
        }
        if ( !_pending.TryGetValue( page, out var request ) )
        {
            request = new( _queuedRenders.Token );
            _pending.Add( page, request );
            _ = RenderAsync( source, page, _epoch, request );
        }

        request.Readers ++;
        return cancellationToken.CanBeCanceled ? WaitForPageAsync( page, request, cancellationToken ) : request.Completion.Task;
    }

    /// <summary>Leaving one viewport must not cancel another reader of the same page.</summary>
    private async Task<byte[]> WaitForPageAsync( int page, PageRequest request, CancellationToken cancellationToken )
    {
        try
        {
            return await request.Completion.Task.WaitAsync( cancellationToken );
        }
        finally
        {
            request.Readers --;
            if ( request.Readers == 0 && _pending.GetValueOrDefault( page ) == request )
            {
                _pending.Remove( page );
                await request.Lifetime.CancelAsync();
            }
        }
    }

    private async Task RenderAsync( ImmutableArray<byte> source, int page, int epoch, PageRequest request )
    {
        var cancellationToken = request.Lifetime.Token;
        var completion = request.Completion;
        try
        {
            var rendering = RenderInSlotAsync( source, page, cancellationToken );
            _ = rendering.ContinueWith( ObserveAbandonedFailure, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default );
            var png = await rendering.WaitAsync( cancellationToken );
            cancellationToken.ThrowIfCancellationRequested();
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
            request.Dispose();
            if ( _pending.GetValueOrDefault( page ) == request )
            {
                _pending.Remove( page );
            }
        }
    }

    /// <summary>Holds a worker slot until the native render really ends, even when its caller stopped waiting.</summary>
    private async Task<byte[]> RenderInSlotAsync( ImmutableArray<byte> source, int page, CancellationToken cancellationToken )
    {
        using var worker = await _workers.EnterAsync( cancellationToken );
        return await Task.Run( () => _render( source, page ), cancellationToken );
    }

    /// <summary>Observes the failure of a render whose caller stopped waiting for it.</summary>
    private static void ObserveAbandonedFailure( Task rendering ) => _ = rendering.Exception;

    private static byte[] RenderPage( ImmutableArray<byte> source, int page, int previewDpi ) => PdfRasterizer.RenderPagePng( source, page - 1, previewDpi );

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
