using Vipl.BookProof.Core;
using Vipl.BookProof.References;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #659, #385 and #603. Native credential reads can complete after cancellation. A delayed
    // result must never restore a disconnected key, contact the API or replace the current reader.
    private async Task PendingCredentialChecks()
    {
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

    private sealed class PendingCredentialStore : ICredentialStore, IDisposable
    {
        internal TaskCompletionSource<string?> Read { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal TaskCompletionSource Removed { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal bool Remembered { get; private set; } = true;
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

        public Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct ) => Task.CompletedTask;

        public Task DeleteAsync( CredentialIdentity identity, CancellationToken ct ) => Removed.Task;
    }
}
