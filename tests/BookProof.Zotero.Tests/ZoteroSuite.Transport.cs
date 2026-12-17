using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #384, #385. Both handlers refuse redirects and cookies. The local API never uses a proxy.
    [ Fact( DisplayName = "Zotero keeps loopback requests local and refuses redirects and cookies on both transports" ) ]
    public void TransportPolicies()
    {
        using var local = ZoteroTransport.Handler( ZoteroSource.Desktop );
        Assert.True( !local.UseProxy );
        Assert.True( !local.AllowAutoRedirect );
        Assert.True( !local.UseCookies );
        using var web = ZoteroTransport.Handler( ZoteroSource.Web );
        Assert.True( web.UseProxy );
        Assert.True( !web.AllowAutoRedirect );
        Assert.True( !web.UseCookies );
    }

    // #659. Requests from a connection share one owner and must not race to open independent transports.
    [ Fact( DisplayName = "Simultaneous Zotero requests share one lazily opened transport" ) ]
    public async Task SharedTransport()
    {
        var opened = 0;
        using var transport = new ZoteroTransport( ZoteroSource.Web, () =>
        {
            Interlocked.Increment( ref opened );
            return new( new SimulatedZoteroWeb() );
        } );
        Assert.True( opened == 0 );
        var requests = Enumerable.Range( 0, 8 ).Select( _ => Task.Run( () => transport.Current ) );
        var clients = await Task.WhenAll( requests );
        Assert.True( opened == 1 );
        Assert.True( clients.All( client => ReferenceEquals( client, clients[ 0 ] ) ) );
    }

    // #659, #384, #385. A delayed request cannot create its first transport after workspace disposal.
    [ Fact( DisplayName = "A closed Zotero workspace cannot open a desktop or web transport for late work" ) ]
    public async Task ClosedTransports()
    {
        var desktop = new ZoteroConnection( () => true, _ =>
        {
        }, UnexpectedTransport );
        var web = new ZoteroWebConnection( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ), () => false, _ => false, UnexpectedTransport );
        desktop.Dispose();
        web.Dispose();
        await ExpectClosed( desktop.CheckAsync( CancellationToken.None ) );
        await ExpectClosed( web.ConnectAsync( SimulatedZoteroWeb.ValidKey, false, CancellationToken.None ) );
    }

    private static HttpMessageInvoker UnexpectedTransport() => throw new CheckFailedException( "A closed workspace opened a new transport" );

    private static async Task ExpectClosed( Task request )
    {
        try
        {
            await request;
            throw new CheckFailedException( "A closed workspace accepted a connection request" );
        }
        catch ( ObjectDisposedException )
        {
            // The request stopped before opening a transport.
        }
    }
}
