namespace Vipl.BookProof.Zotero;

/// <summary>One on-demand transport for the lifetime of a workspace connection, including concurrent first requests.</summary>
internal sealed class ZoteroTransport( ZoteroSource source, Func<HttpMessageInvoker>? open ) : IDisposable
{
    private readonly Lock _gate = new();
    private HttpMessageInvoker? _current;
    private bool _disposed;

    internal HttpMessageInvoker Current
    {
        get
        {
            lock ( _gate )
            {
                ObjectDisposedException.ThrowIf( _disposed, this );
                return _current ??= open is null ? new( Handler( source ) ) : open();
            }
        }
    }

    /// <summary>Keep desktop requests on loopback and never forward web credentials to a redirect or a cookie store.</summary>
    internal static SocketsHttpHandler Handler( ZoteroSource source )
    {
        if ( OperatingSystem.IsBrowser() )
        {
            throw new PlatformNotSupportedException( source == ZoteroSource.Desktop ? ZoteroUiText.ZoteroDesktopOnly : ZoteroUiText.ZoteroWebDesktopOnly );
        }

        return new()
        {
            UseProxy = source == ZoteroSource.Web,
            AllowAutoRedirect = false,
            UseCookies = false
        };
    }

    public void Dispose()
    {
        HttpMessageInvoker? current;
        lock ( _gate )
        {
            _disposed = true;
            current = _current;
            _current = null;
        }

        current?.Dispose();
    }
}
