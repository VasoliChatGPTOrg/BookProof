using System.Net;
using Vipl.BookProof.Core;
using Vipl.BookProof.References;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    private async Task ConnectionChecks()
    {
        // #384, #659: the desktop session opens its transport on demand and keeps the last readable library list offline.
        await Test( "The desktop session connects on demand and keeps its libraries offline",
            async () =>
        {
            var connected = false;
            var offline = false;
            var opened = 0;
            using var session = new ZoteroConnection( () => connected, value => connected = value, OpenTransport );
            session.Remember( true );
            Check( session.Connected && connected && opened == 0, "Remembering a desktop connection opened the transport" );
            var libraries = await session.LibrariesAsync( CancellationToken.None );
            Check( libraries is [ { Group: false } ] && opened == 1, "The desktop connection failed to list its library" );
            offline = true;
            var cached = await session.LibrariesAsync( CancellationToken.None );
            Check( libraries.SequenceEqual( cached ) && opened == 1, "Going offline lost the desktop library" );
            session.Remember( false );
            Check( !connected && !session.Connected, "Disconnecting left the desktop preference enabled" );
            return;

            HttpMessageInvoker OpenTransport()
            {
                opened ++;
                return new( new ScriptedTransport( _ => offline ? new( HttpStatusCode.ServiceUnavailable ) : ZoteroAnswer( "[]" ) ) );
            }
        } );

        // #385, #603, #659: the standalone package supports session-only devices, and clearing a session removes its reader.
        await Test( "The web session stays offline at startup and disconnects on a device without protected storage",
            async () =>
        {
            using var api = new SimulatedZoteroWeb();
            var preferenceWrites = 0;
            using var session = new ZoteroWebConnection( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ),
                () => false, SavePreference, () => new( api, disposeHandler: false ) );
            var initial = await session.RefreshAsync( CancellationToken.None );
            Check( initial is null && !session.HasKey && api.Requests.Count == 0, "Starting a disconnected session contacted the web API" );
            var status = await session.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, CancellationToken.None );
            Check( status == ReferenceProviderStatus.Connected && session.KeyKept == ZoteroWebKeyKept.StoreRefused && session.Reader is not null,
                "The session-only device failed to report the unavailable store" );
            var disconnected = await session.DisconnectAsync();
            Check( disconnected && !session.HasKey && session.Reader is null && preferenceWrites == 0, "A session-only connection left saved state" );
            return;

            bool SavePreference( bool remember )
            {
                preferenceWrites ++;
                return true;
            }
        } );
    }
}
