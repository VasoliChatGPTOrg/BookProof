using System.Net;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

// #667 and #581. A remembered key is this module's own state and needs no window, so these checks moved here from
// GuiSuite.ZoteroWebCredentials with the same assertions. The GUI suite keeps what the reader sees of it in the connect dialog, on the
// status line and on the ribbon.
public sealed partial class ZoteroSuite
{
    // #659 and #603: neither a damaged choice nor an unknown numeric value is consent to reconnect.
    [ Fact( DisplayName = "Unknown and damaged Zotero preferences stay offline without reading credentials" ) ]
    public async Task IgnoresDamagedChoices()
    {
        using RememberingDevice device = new();
        var desktopPath = Path.Combine( device.Folder, ZoteroPreferenceJson.DesktopSettingsFile );
        foreach ( var stored in new[] { "2", "{", "null" } )
        {
            await File.WriteAllTextAsync( desktopPath, stored, TestContext.Current.CancellationToken );
            await File.WriteAllTextAsync( device.SettingsPath, stored, TestContext.Current.CancellationToken );
            using var desktop = ZoteroModule.Desktop( desktopPath );
            var web = device.Start();
            Assert.True( !desktop.Connected && !web.HasKey && device.Store.Requests == 0 );
            Assert.Equal( stored, await File.ReadAllTextAsync( desktopPath, TestContext.Current.CancellationToken ) );
            Assert.Equal( stored, await File.ReadAllTextAsync( device.SettingsPath, TestContext.Current.CancellationToken ) );
        }
    }

    // Issue #603 (storage, replacing the key, disconnect and removal, restart, isolation of identities, offline work): a key
    // is kept in the platform store only when the reader asks to remember it, replaced by a newly accepted key, removed on
    // disconnect or when the API refuses it, and after a restart used first when the reader refreshes, never at startup;
    // other providers' and accounts' secrets are never read or removed, and an unreachable API keeps the remembered key.
    // This protects the reader from a key that lingers, leaks across identities or contacts Zotero without being asked.
    [ Fact( DisplayName = "The Zotero web API key is remembered only on request, replaced, removed on disconnect or refusal, isolated from other identities, kept offline and used after a restart only when the reader refreshes" ) ]
    public async Task KeepsRememberedKey()
    {
        using RememberingDevice device = new();
        var ( store, api ) = ( device.Store, device.Api );
        CredentialIdentity otherAccount = new( ZoteroWebConnection.KeyIdentity.Service, "other-account" );
        CredentialIdentity otherProvider = new( "other-provider", ZoteroWebConnection.KeyIdentity.Account );
        store.Secrets[ otherAccount ] = "OtherAccountSecret000001";
        store.Secrets[ otherProvider ] = "OtherProviderSecret00001";

        // A session-only key never touches the store, and a restart has nothing to reconnect with.
        var first = device.Start();
        await Connect( first, SimulatedZoteroWeb.ValidKey, false );
        Assert.True( first is { KeyKept: ZoteroWebKeyKept.ForSession, KeyRemembered: false } && store.Requests == 0 && device.StoredKey is null,
            "A key the reader did not ask to remember reached the store" );
        var restarted = device.Start();
        Assert.True( !restarted.HasKey && await Refresh( restarted ) is null && store.Requests == 0, "A restart reconnected without a remembered key" );

        // Remembering keeps the key under its own identity only; the preference file records the choice, not the key.
        await Connect( restarted, SimulatedZoteroWeb.ValidKey, true );
        Assert.True( restarted is { KeyKept: ZoteroWebKeyKept.OnDevice, KeyRemembered: true } && device.StoredKey == SimulatedZoteroWeb.ValidKey,
            "A key the reader asked to remember was not kept" );
        device.HasNoKeyOnDisk();

        // After a restart nothing is read or sent until the reader refreshes; then the remembered key connects.
        var sent = api.Requests.Count;
        var asked = store.Requests;
        var later = device.Start();
        Assert.True( later is { HasKey: true, KeyRemembered: true, Status: null, Reader: null } && api.Requests.Count == sent && store.Requests == asked,
            "Startup read the store or contacted the API" );
        Assert.Equal( ReferenceProviderStatus.Connected, await Refresh( later ) );
        Assert.True( later is { Reader: not null, AccountName: "reader" } && api.Requests.Skip( sent ).All( request => request.Key == SimulatedZoteroWeb.ValidKey ),
            "Refresh did not reconnect with the remembered key" );

        // A newly accepted key replaces the remembered one; a refused replacement changes nothing.
        await Connect( later, SimulatedZoteroWeb.AllGroupsKey, true );
        Assert.Equal( SimulatedZoteroWeb.AllGroupsKey, device.StoredKey );
        await Connect( later, "Wrong000000000000000000A", true, ReferenceProviderStatus.Unauthorized );
        Assert.True( device.StoredKey == SimulatedZoteroWeb.AllGroupsKey && later.Status == ReferenceProviderStatus.Connected,
            "A refused key replaced the remembered one or the connection" );

        // Replacing it with a session-only key removes the remembered one, so a restart does not bring the old key back.
        await Connect( later, SimulatedZoteroWeb.ValidKey, false );
        Assert.True( device.StoredKey is null && !later.KeyRemembered && !device.Start().HasKey, "A session-only replacement left the old key remembered" );

        // Offline, Refresh reports the unreachable API and keeps the remembered key for when it answers again.
        await Connect( later, SimulatedZoteroWeb.ValidKey, true );
        api.Offline = true;
        var offline = device.Start();
        Assert.Equal( ReferenceProviderStatus.NotRunning, await Refresh( offline ) );
        Assert.True( offline.KeyRemembered && device.StoredKey == SimulatedZoteroWeb.ValidKey && offline.Reader is not null, "An unreachable API removed the remembered key or the reader" );
        api.Offline = false;
        Assert.Equal( ReferenceProviderStatus.Connected, await Refresh( offline ) );

        // Disconnect removes the remembered key and the choice; a restart has nothing to use.
        Assert.True( await offline.DisconnectAsync() );
        Assert.True( device.StoredKey is null && offline is { KeyRemembered: false, HasKey: false } && !device.Start().HasKey, "Disconnect left the remembered key behind" );

        // A key the API revoked is removed from the store when a refresh after a restart learns it.
        await Connect( device.Start(), SimulatedZoteroWeb.ValidKey, true );
        api.Override = _ => ZoteroAnswer( "Invalid key", status: HttpStatusCode.Forbidden );
        var revoked = device.Start();
        Assert.Equal( ReferenceProviderStatus.Unauthorized, await Refresh( revoked ) );
        Assert.True( device.StoredKey is null && !revoked.KeyRemembered, "A revoked key stayed remembered" );
        api.Override = null;

        // A key removed from the store outside BookProof is reported as missing; another identity's secret is never used instead.
        await Connect( device.Start(), SimulatedZoteroWeb.ValidKey, true );
        store.Secrets.Remove( ZoteroWebConnection.KeyIdentity );
        sent = api.Requests.Count;
        var removed = device.Start();
        Assert.True( await Refresh( removed ) is null && !removed.KeyRemembered && api.Requests.Count == sent, "A key missing from the store was replaced by another or reported as present" );
        Assert.True( store.Secrets.Count == 2 && store.Secrets[ otherAccount ] == "OtherAccountSecret000001" && store.Secrets[ otherProvider ] == "OtherProviderSecret00001",
            "Another account's or provider's secret was changed or removed" );
    }

    // #603, #659: if saving the opt-in fails after the keychain accepts a key, remove that key and keep only the live session.
    [ Fact( DisplayName = "Zotero removes a newly stored key when its preference cannot be saved" ) ]
    public async Task RemovesUnsavedKey()
    {
        using RememberingDevice device = new();
        Directory.CreateDirectory( device.SettingsPath );
        var session = device.Start();
        await Connect( session, SimulatedZoteroWeb.ValidKey, true );
        Assert.True( session.Reader is not null, "An unsaved preference discarded the live session" );
        Assert.True( session is { KeyKept: ZoteroWebKeyKept.StoreRefused, KeyRemembered: false }, "An unsaved preference was reported as remembered" );
        Assert.True( device.StoredKey is null && !device.Start().HasKey, "An unsaved preference left a key in protected storage" );
    }

    // Issue #603 (unavailable or denied store, explicit session-only fallback, no leaks): a device without a store, a store
    // that refuses to keep, give or remove the key, never makes the key land anywhere else; the key lasts for the session,
    // a refused read sends nothing, and a key the store would not remove is never used again. This protects against a
    // silent downgrade to insecure storage and against reconnecting with a key the reader tried to remove.
    [ Fact( DisplayName = "An unavailable or refusing credential store keeps the Zotero web API key for the session only, sends nothing it could not read and never stores the key elsewhere" ) ]
    public async Task KeepsRefusedKeyForSession()
    {
        using RememberingDevice device = new();
        var ( store, api ) = ( device.Store, device.Api );

        // Without a store, a request to remember connects for the session and says the store refused.
        store.Availability = CredentialStoreAvailability.SecretServiceMissing;
        var connection = device.Start();
        Assert.Equal( CredentialStoreAvailability.SecretServiceMissing, await connection.StorageAsync( CancellationToken.None ) );
        await Connect( connection, SimulatedZoteroWeb.ValidKey, true );
        Assert.True( connection is { KeyKept: ZoteroWebKeyKept.StoreRefused, KeyRemembered: false } && !device.Start().HasKey,
            "A device without a store remembered the key or refused the connection" );

        // The platform store of a head without one keeps nothing and refuses to write.
        var platformless = device.Start( new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore ) );
        await Connect( platformless, SimulatedZoteroWeb.ValidKey, true );
        Assert.True( platformless is { KeyKept: ZoteroWebKeyKept.StoreRefused, KeyRemembered: false }, "The store of a head without protected storage kept the key" );

        // A store that refuses to keep the key leaves it for the session only.
        store.Availability = CredentialStoreAvailability.Available;
        store.RefuseWrites = true;
        await Connect( device.Start(), SimulatedZoteroWeb.ValidKey, true );
        Assert.True( device.StoredKey is null && !device.Start().HasKey, "A refused write was reported as remembered" );
        store.RefuseWrites = false;

        // A store that refuses to give the remembered key after a restart is reported, and nothing is sent to the API.
        await Connect( device.Start(), SimulatedZoteroWeb.ValidKey, true );
        store.RefuseReads = true;
        var sent = api.Requests.Count;
        var locked = device.Start();
        // #675 and #603. Preserve the scripted native refusal code across a lazy read after restart.
        var refusal = await Assert.ThrowsAsync<CredentialStoreException>( () => Refresh( locked ) );
        Assert.Equal( - 128, refusal.PlatformCode );
        Assert.True( locked.Status is null && locked.KeyRemembered && api.Requests.Count == sent, "A refused read sent something or forgot the choice" );
        store.RefuseReads = false;

        // A store that refuses to remove the key is reported, and the key is never used again.
        store.RefuseDeletes = true;
        var kept = device.Start();
        Assert.False( await kept.DisconnectAsync() );
        Assert.True( device.StoredKey == SimulatedZoteroWeb.ValidKey && !kept.KeyRemembered && !device.Start().HasKey, "A refused removal was reported as done or the key stays in use" );
        device.HasNoKeyOnDisk();
    }

    private static async Task Connect( ZoteroWebConnection connection, string key, bool remember, ReferenceProviderStatus expected = ReferenceProviderStatus.Connected ) =>
        Assert.Equal( expected, await connection.ConnectAsync( key, remember, CancellationToken.None ) );

    private static Task<ReferenceProviderStatus?> Refresh( ZoteroWebConnection connection ) => connection.RefreshAsync( CancellationToken.None );

    /// <summary>
    /// A device's credential store and preference file that outlive one connection, so a new connection over them is what
    /// the application composes after a restart. The fake store and keys never reach a real keychain or the network.
    /// </summary>
    private sealed class RememberingDevice : IDisposable
    {
        private readonly List<ZoteroWebConnection> _connections = [];

        internal string Folder { get; } = Directory.CreateTempSubdirectory( "bookproof-zotero" ).FullName;

        internal string SettingsPath => Path.Combine( Folder, ZoteroPreferenceJson.WebSettingsFile );

        internal ScriptedCredentialStore Store { get; } = new()
        {
            Availability = CredentialStoreAvailability.Available
        };

        internal SimulatedZoteroWeb Api { get; } = new();

        internal string? StoredKey => Store.Secrets.GetValueOrDefault( ZoteroWebConnection.KeyIdentity );

        /// <summary>Composes the connection as the application does at startup, which asks neither the store nor the API.</summary>
        internal ZoteroWebConnection Start( ICredentialStore? store = null )
        {
            var connection = ZoteroModule.Web( store ?? Store, SettingsPath, () => new( Api, disposeHandler: false ) );
            _connections.Add( connection );
            return connection;
        }

        internal void HasNoKeyOnDisk() => Assert.DoesNotContain( Directory.EnumerateFiles( Folder ),
            path => File.ReadAllText( path ).Contains( SimulatedZoteroWeb.ValidKey, StringComparison.Ordinal ) );

        public void Dispose()
        {
            _connections.ForEach( connection => connection.Dispose() );
            Api.Dispose();
            Directory.Delete( Folder, recursive: true );
        }
    }
}
