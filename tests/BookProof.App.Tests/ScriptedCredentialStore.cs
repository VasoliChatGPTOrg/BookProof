using Vipl.BookProof.Zotero.Desktop.Localization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Stands in for the platform's credential store so no test touches the user's real one: it keeps fake secrets in
/// memory, reports the <see cref="Availability"/> a test chooses and refuses reads, writes or removals on request, as a
/// locked keychain or a user who denies access does. It counts every request, so a test can show the store was not asked.
/// </summary>
internal sealed class ScriptedCredentialStore : ICredentialStore
{
    internal CredentialStoreAvailability Availability { get; set; } = CredentialStoreAvailability.NoPlatformStore;

    internal bool RefuseReads { get; set; }

    internal bool RefuseWrites { get; set; }

    internal bool RefuseDeletes { get; set; }

    internal Dictionary<CredentialIdentity, string> Secrets { get; } = [];

    /// <summary>How many reads, writes and removals were asked of the store.</summary>
    internal int Requests { get; private set; }

    public Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct ) => Task.FromResult( Availability );

    public Task<string?> ReadAsync( CredentialIdentity identity, CancellationToken ct )
    {
        Requests ++;
        if ( Availability != CredentialStoreAvailability.Available )
            return Task.FromResult<string?>( null );
        return RefuseReads ? Task.FromException<string?>( Refusal() ) : Task.FromResult( Secrets.GetValueOrDefault( identity ) );
    }

    public Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct )
    {
        Requests ++;
        if ( Availability != CredentialStoreAvailability.Available || RefuseWrites )
            return Task.FromException( Refusal() );
        Secrets[ identity ] = secret;
        return Task.CompletedTask;
    }

    public Task DeleteAsync( CredentialIdentity identity, CancellationToken ct )
    {
        Requests ++;
        if ( Availability != CredentialStoreAvailability.Available )
            return Task.CompletedTask;
        if ( RefuseDeletes )
            return Task.FromException( Refusal() );
        Secrets.Remove( identity );
        return Task.CompletedTask;
    }

    private static CredentialStoreException Refusal() => new( ZoteroDesktopErrors.CredentialStoreRefused, - 128 );
}
