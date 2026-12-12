using System.Net;
using Vipl.BookProof.Core;
using Vipl.BookProof.References;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    private async Task ConnectionChecks()
    {
        // #659, #384 and #385: each library keeps its reader, even if the two sources use the same display name.
        // Disconnecting a source while the other is still listing libraries must discard the disconnected results.
        await Test( "The library list retains current readers and drops a source disconnected during enumeration",
            async () =>
        {
            using var api = new SimulatedZoteroWeb();
            var connected = false;
            using var desktop = new ZoteroConnection( () => connected, value => connected = value,
                () => new( new ScriptedTransport( _ => ZoteroAnswer( "[]" ) ) ) );
            using var web = new ZoteroWebConnection( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ),
                () => false, _ => true, () => new( api, disposeHandler: false ) );
            var providers = new ReferenceProviders( desktop, web );
            Check( !providers.AnyReadable && ( await providers.LibrariesAsync( CancellationToken.None ) ).IsEmpty && api.Requests.Count == 0,
                "A disconnected source was contacted" );
            desktop.Remember( true );
            await web.ConnectAsync( SimulatedZoteroWeb.ValidKey, false, CancellationToken.None );
            var libraries = await providers.LibrariesAsync( CancellationToken.None );
            Check( providers.AnyReadable && libraries.Length > 1 && libraries[ 0 ].Source == ZoteroSource.Desktop &&
                ReferenceEquals( libraries[ 0 ].Reader, desktop.Reader ) && libraries.Skip( 1 ).All( library =>
                    library.Source == ZoteroSource.Web && ReferenceEquals( library.Reader, web.Reader ) ),
                "A library lost its source or reader" );

            api.Override = _ =>
            {
                desktop.Remember( false );
                return null;
            };
            var remaining = await providers.LibrariesAsync( CancellationToken.None );
            Check( !desktop.Connected && remaining.SequenceEqual( libraries.Skip( 1 ) ),
                "Disconnecting the desktop during the web listing left its libraries available" );
            await web.DisconnectAsync();
            Check( !providers.AnyReadable && ( await providers.LibrariesAsync( CancellationToken.None ) ).IsEmpty,
                "Disconnected libraries survived in the next listing" );
        } );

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
