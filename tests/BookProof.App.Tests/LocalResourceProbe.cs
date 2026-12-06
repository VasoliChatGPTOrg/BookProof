using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Vipl.BookProof.App.Tests;

/// <summary>Records attempted resource connections without depending on an external service.</summary>
internal sealed class LocalResourceProbe : IDisposable
{
    private readonly TcpListener _listener = new( IPAddress.Loopback, 0 );
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private int _connections;

    internal string Address { get; }

    internal int Connections => Volatile.Read( ref _connections );

    internal LocalResourceProbe()
    {
        _listener.Start();
        Address = $"http://127.0.0.1:{( ( IPEndPoint ) _listener.LocalEndpoint ).Port}/";
        _accepting = Task.Run( AcceptAsync );
    }

    private async Task AcceptAsync()
    {
        var response = Encoding.ASCII.GetBytes( "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nContent-Type: text/css\r\nConnection: close\r\n\r\n  " );
        try
        {
            while ( !_stop.IsCancellationRequested )
            {
                using var client = await _listener.AcceptTcpClientAsync( _stop.Token ).ConfigureAwait(false);
                Interlocked.Increment( ref _connections );
                try
                {
                    await client.GetStream().WriteAsync( response, _stop.Token ).ConfigureAwait(false);
                }
                catch ( IOException )
                {
                }
            }
        }
        catch ( OperationCanceledException ) when ( _stop.IsCancellationRequested )
        {
        }
        catch ( SocketException ) when ( _stop.IsCancellationRequested )
        {
        }
        catch ( ObjectDisposedException ) when ( _stop.IsCancellationRequested )
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _accepting.GetAwaiter().GetResult();
        _stop.Dispose();
    }
}
