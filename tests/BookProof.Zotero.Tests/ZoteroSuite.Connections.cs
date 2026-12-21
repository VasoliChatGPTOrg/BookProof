using System.Net;
using Vipl.BookProof.References;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #659, #384 and #385: each library keeps its reader, even if the two sources use the same display name.
    // #687. Shared by the reader-update and Update records checks: a web connection over the simulated API with no platform credential store.
    private static ZoteroWebConnection UnsavedWebConnection( SimulatedZoteroWeb api ) =>
        new( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ), () => false, _ => true, () => new( api, disposeHandler: false ) );

    // Disconnecting a source while the other is still listing libraries must discard the disconnected results.
    [ Fact( DisplayName = "The library list retains current readers and drops a source disconnected during enumeration" ) ]
    public async Task UpdatesReaders()
    {
        using var api = new SimulatedZoteroWeb();
        var connected = false;
        using var desktop = new ZoteroConnection( () => connected, value => connected = value, () => new( new ScriptedTransport( _ => ZoteroAnswer( "[]" ) ) ) );
        using var web = UnsavedWebConnection( api );
        var providers = new ReferenceProviders( desktop, web );
        Assert.True( !providers.AnyReadable
            && ( await providers.LibrariesAsync( CancellationToken.None ) ).IsEmpty
            && api.Requests.Count == 0, "A disconnected source was contacted" );
        desktop.Remember( true );
        await web.ConnectAsync( SimulatedZoteroWeb.ValidKey, false, CancellationToken.None );
        var libraries = await providers.LibrariesAsync( CancellationToken.None );
        Assert.True( providers.AnyReadable
            && libraries.Length > 1
            && libraries[ 0 ].Source == ZoteroSource.Desktop
            && ReferenceEquals( libraries[ 0 ].Reader, desktop.Reader )
            && libraries.Skip( 1 ).All( library => library.Source == ZoteroSource.Web
            && ReferenceEquals( library.Reader, web.Reader ) ),
            "A library lost its source or reader" );
        api.Override = _ =>
        {
            desktop.Remember( false );
            return null;
        };
        var remaining = await providers.LibrariesAsync( CancellationToken.None );
        Assert.True( !desktop.Connected
            && remaining.SequenceEqual( libraries.Skip( 1 ) ), "Disconnecting the desktop during the web listing left its libraries available" );
        await web.DisconnectAsync();
        Assert.True( !providers.AnyReadable
            && ( await providers.LibrariesAsync( CancellationToken.None ) ).IsEmpty, "Disconnected libraries survived in the next listing" );
    }

    // #384, #659: the desktop session opens its transport on demand and keeps the last readable library list offline.
    [ Fact( DisplayName = "The desktop session connects on demand and keeps its libraries offline" ) ]
    public async Task ConnectsDesktopOnDemand()
    {
        var connected = false;
        var offline = false;
        var opened = 0;
        using var session = new ZoteroConnection( () => connected, value => connected = value, OpenTransport );
        session.Remember( true );
        Assert.True( session.Connected && connected && opened == 0, "Remembering a desktop connection opened the transport" );
        var libraries = await session.LibrariesAsync( CancellationToken.None );
        Assert.True( libraries is [ { Group: false } ] && opened == 1, "The desktop connection failed to list its library" );
        offline = true;
        var cached = await session.LibrariesAsync( CancellationToken.None );
        Assert.True( libraries.SequenceEqual( cached ) && opened == 1, "Going offline lost the desktop library" );
        session.Remember( false );
        Assert.True( !connected && !session.Connected, "Disconnecting left the desktop preference enabled" );
        return;
        HttpMessageInvoker OpenTransport()
        {
            opened ++;
            return new( new ScriptedTransport( _ => offline ? new( HttpStatusCode.ServiceUnavailable ) : ZoteroAnswer( "[]" ) ) );
        }
    }

    // #385, #603, #659: the standalone package supports session-only devices, and clearing a session removes its reader.
    [ Fact( DisplayName = "The web session stays offline at startup and disconnects on a device without protected storage" ) ]
    public async Task StartsWebOffline()
    {
        using var api = new SimulatedZoteroWeb();
        var preferenceWrites = 0;
        using var session = new ZoteroWebConnection( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ), () => false, SavePreference, () => new( api, disposeHandler: false ) );
        var initial = await session.RefreshAsync( CancellationToken.None );
        Assert.True( initial is null && !session.HasKey && api.Requests.Count == 0, "Starting a disconnected session contacted the web API" );
        var status = await session.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, CancellationToken.None );
        Assert.True( status == ReferenceProviderStatus.Connected
            && session is { KeyKept: ZoteroWebKeyKept.StoreRefused, Reader: not null }, "The session-only device failed to report the unavailable store" );
        var disconnected = await session.DisconnectAsync();
        Assert.True( disconnected && session is { HasKey: false, Reader: null } && preferenceWrites == 0, "A session-only connection left saved state" );
        return;
        bool SavePreference( bool remember )
        {
            preferenceWrites ++;
            return true;
        }
    }
}
