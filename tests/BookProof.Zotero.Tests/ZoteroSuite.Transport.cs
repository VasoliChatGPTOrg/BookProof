using Vipl.BookProof.Core;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #384, #385. Both handlers refuse redirects and cookies. The local API never uses a proxy.
    private static Task TransportPolicies()
    {
        using var local = ZoteroTransport.Handler( ZoteroSource.Desktop );
        Check( !local.UseProxy );
        Check( !local.AllowAutoRedirect );
        Check( !local.UseCookies );

        using var web = ZoteroTransport.Handler( ZoteroSource.Web );
        Check( web.UseProxy );
        Check( !web.AllowAutoRedirect );
        Check( !web.UseCookies );
        return Task.CompletedTask;
    }

    // #659. Requests from a connection share one owner and must not race to open independent transports.
    private static async Task SharedTransport()
    {
        var opened = 0;
        using var transport = new ZoteroTransport( ZoteroSource.Web, () =>
        {
            Interlocked.Increment( ref opened );
            return new( new SimulatedZoteroWeb() );
        } );
        Check( opened == 0 );
        var requests = Enumerable.Range( 0, 8 ).Select( _ => Task.Run( () => transport.Current ) );
        var clients = await Task.WhenAll( requests );
        Check( opened == 1 );
        Check( clients.All( client => ReferenceEquals( client, clients[ 0 ] ) ) );
    }

    // #659, #384, #385. A delayed request cannot create its first transport after workspace disposal.
    private static async Task ClosedTransports()
    {
        var desktop = new ZoteroConnection( () => true, _ =>
        {
        }, UnexpectedTransport );
        var web = new ZoteroWebConnection( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ),
            () => false, _ => false, UnexpectedTransport );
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
