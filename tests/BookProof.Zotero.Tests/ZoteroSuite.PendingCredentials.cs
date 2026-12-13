using Vipl.BookProof.Core;
using Vipl.BookProof.References;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #659, #385 and #603. Native credential reads can complete after cancellation. A delayed
    // result must never restore a disconnected key, contact the API or replace the current reader.
    private async Task PendingCredentialChecks()
    {
        await Test( "A replacement web key is saved only after the previous key has been removed", ReconnectedDuringWrite );
        await Test( "Refused removal of a superseded write reaches Disconnect without enabling the key", RefusedLateRemoval );
        await Test( "Disconnect during a new web connection stops key storage and sign-in", DisconnectedWhileConnecting );
        await Test( "A cancelled or disconnected platform write cannot silently sign the reader back in", SupersededKeyWrite );
        await Test( "Disconnect wins even when a native credential read completes before deletion",
            async () =>
            {
                using var store = new PendingCredentialStore();
                var refresh = store.Web.RefreshAsync( CancellationToken.None );
                var disconnect = store.Web.DisconnectAsync();
                Check( !store.Web.HasKey && !disconnect.IsCompleted );
                store.Read.SetResult( SimulatedZoteroWeb.ValidKey );
                Check( await refresh is null && store.Api.Requests.Count == 0 );
                store.Removed.SetResult();
                Check( await disconnect && store.Web is { HasKey: false, Reader: null, Status: null } );
                Check( !store.Remembered );
            } );

        await Test( "A cancelled credential read leaves the remembered choice available for an explicit retry",
            async () =>
            {
                using var store = new PendingCredentialStore();
                using var cancel = new CancellationTokenSource();
                var refresh = store.Web.RefreshAsync( cancel.Token );
                await cancel.CancelAsync();
                store.Read.SetResult( SimulatedZoteroWeb.ValidKey );
                Check( await RefusedAsync<OperationCanceledException>( () => refresh ) );
                Check( store.Web is { KeyRemembered: true, Reader: null, Status: null } );
                Check( store.Api.Requests.Count == 0 );
                Check( await store.Web.RefreshAsync( CancellationToken.None ) == ReferenceProviderStatus.Connected && store.ReadCount == 2 );
            } );

        await Test( "Disconnect during key validation prevents any following library requests",
            async () =>
            {
                using var store = new PendingCredentialStore();
                store.Read.SetResult( SimulatedZoteroWeb.ValidKey );
                store.Removed.SetResult();
                Task<bool>? disconnected = null;
                store.Api.Override = _ =>
                {
                    disconnected ??= store.Web.DisconnectAsync();
                    return null;
                };
                Check( await store.Web.RefreshAsync( CancellationToken.None ) is null );
                Check( disconnected is not null && await disconnected );
                Check( store.Api.Requests.Count == 1 && !store.Web.HasKey );
            } );

        await Test( "A late credential result cannot replace a newer key or clear its saved preference",
            async () =>
            {
                foreach ( var answer in new[] { SimulatedZoteroWeb.ValidKey, null } )
                {
                    using var store = new PendingCredentialStore();
                    var refresh = store.Web.RefreshAsync( CancellationToken.None );
                    Check( await store.Web.ConnectAsync( SimulatedZoteroWeb.AllGroupsKey, true, CancellationToken.None ) == ReferenceProviderStatus.Connected );
                    var reader = store.Web.Reader;
                    var count = store.Api.Requests.Count;
                    store.Read.SetResult( answer );
                    await refresh;
                    Check( reader is not null && ReferenceEquals( reader, store.Web.Reader ) && store.Remembered );
                    Check( store.Api.Requests.Count == count );
                }
            } );
    }

    // #385, #603 and #659. A late acceptance or platform write must not reverse a disconnect.
    private static async Task DisconnectedWhileConnecting()
    {
        using var store = new PendingCredentialStore();
        store.Removed.SetResult();
        Task<bool>? disconnect = null;
        store.Api.Override = _ =>
        {
            disconnect ??= store.Web.DisconnectAsync();
            return null;
        };

        var connecting = store.Web.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, CancellationToken.None );
        Check( await RefusedAsync<OperationCanceledException>( () => connecting ) );
        Check( disconnect is not null && await disconnect && !store.Writing.Task.IsCompleted );
        Check( store.Web is { HasKey: false, Reader: null, Status: null } );
    }

    // Native writes can already be in progress when cancellation reaches the dialog. A key
    // written after that point must be removed, including on the first device connection.
    private static async Task SupersededKeyWrite()
    {
        foreach ( var disconnect in new[] { true, false } )
        {
            using var store = FirstKeyWrite();
            store.Removed.SetResult();
            using var cancellation = new CancellationTokenSource();
            var connecting = store.Web.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, cancellation.Token );
            await store.WaitForWriteAsync( connecting );
            var removal = disconnect ? store.Web.DisconnectAsync() : null;
            if ( !disconnect )
            {
                await cancellation.CancelAsync();
            }

            store.Written.SetResult();
            Check( await RefusedAsync<OperationCanceledException>( () => connecting ) );
            Check( removal is null || await removal );
            Check( store.Web is { HasKey: false, Reader: null, Status: null } );
            Check( store is { Remembered: false, Stored: false } );
        }
    }

    // #603. Deletion failure must still reach the caller when a pending write is being rolled back.
    private static async Task RefusedLateRemoval()
    {
        using var store = FirstKeyWrite();
        var connecting = store.Web.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, CancellationToken.None );
        await store.WaitForWriteAsync( connecting );
        var removal = store.Web.DisconnectAsync();
        Check( !removal.IsCompleted && !store.Web.HasKey );
        store.Removed.SetException( new CredentialStoreException( nameof( RefusedLateRemoval ) ) );
        store.Written.SetResult();
        Check( !await removal && store is { Stored: true, Remembered: false } );
        Check( await RefusedAsync<OperationCanceledException>( () => connecting ) && !store.Web.HasKey );
        Check( await store.Web.RefreshAsync( CancellationToken.None ) is null && store.ReadCount == 0 );
    }

    // #603 and #659. Two accounts share one platform slot. A slow rollback for the first
    // must finish before the second writes, or it can destroy the accepted replacement.
    private static async Task ReconnectedDuringWrite()
    {
        using var store = FirstKeyWrite();
        var first = store.Web.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, CancellationToken.None );
        await store.WaitForWriteAsync( first );
        var disconnect = store.Web.DisconnectAsync();
        var replacement = store.Web.ConnectAsync( SimulatedZoteroWeb.AllGroupsKey, true, CancellationToken.None );
        store.Written.SetResult();
        await Task.WhenAny( store.Removing.Task, first, replacement );
        Check( store.Removing.Task.IsCompleted && !replacement.IsCompleted && !store.Remembered );
        store.Removed.SetResult();
        Check( await disconnect && await RefusedAsync<OperationCanceledException>( () => first ) );
        Check( await replacement == ReferenceProviderStatus.Connected );
        Check( store is { Stored: true, Remembered: true, Web.KeyKept: ZoteroWebKeyKept.OnDevice } );
    }

    private static PendingCredentialStore FirstKeyWrite() => new()
    {
        Remembered = false,
        HoldWrite = true
    };

    // #385 and #603. Preserve the immediate default write and controlled removal from 6504ef41.
    // Only tests that opt in to HoldWrite delay a successful platform write past cancellation.
    private sealed class PendingCredentialStore : ICredentialStore, IDisposable
    {
        internal TaskCompletionSource<string?> Read { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal TaskCompletionSource Removed { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal bool Remembered { get; set; } = true;
        internal TaskCompletionSource Removing { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal int ReadCount { get; private set; }

        internal SimulatedZoteroWeb Api { get; } = new();
        internal ZoteroWebConnection Web { get; }

        internal PendingCredentialStore() => Web = new( this, () => Remembered, Save, () => new( Api, disposeHandler: false ) );

        public void Dispose()
        {
            Web.Dispose();
            Api.Dispose();
        }

        private bool Save( bool remember )
        {
            Remembered = remember;
            return true;
        }

        public Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct ) => Task.FromResult( CredentialStoreAvailability.Available );

        public Task<string?> ReadAsync( CredentialIdentity identity, CancellationToken ct )
        {
            ReadCount ++;
            return Read.Task;
        }

        internal bool HoldWrite { get; init; }
        internal bool Stored { get; private set; }
        internal TaskCompletionSource Writing { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal TaskCompletionSource Written { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        internal async Task WaitForWriteAsync( Task connecting )
        {
            await Task.WhenAny( Writing.Task, connecting );
            Check( Writing.Task.IsCompleted && !connecting.IsCompleted );
        }

        public async Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct )
        {
            Writing.TrySetResult();
            if ( HoldWrite )
            {
                await Written.Task;
            }

            Stored = true;
        }

        public async Task DeleteAsync( CredentialIdentity identity, CancellationToken ct )
        {
            Removing.TrySetResult();
            await Removed.Task;
            Stored = false;
        }
    }
}
