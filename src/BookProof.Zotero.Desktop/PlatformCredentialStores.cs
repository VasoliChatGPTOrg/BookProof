using Vipl.BookProof.Zotero.Desktop.Localization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Zotero.Desktop;

/// <summary>
/// Chooses the protected credential storage of the desktop system the application runs on: Credential Manager on
/// Windows, the login Keychain on macOS and the Secret Service on Linux. Any other system gets a store that keeps nothing,
/// so a secret lasts for the session only; the single-view heads (browser, Android, iOS) supply their own factory that
/// always does. Creating a store asks the platform nothing.
/// </summary>
public static class PlatformCredentialStores
{
    public static ICredentialStore Create()
    {
        if ( OperatingSystem.IsWindows() )
            return new WindowsCredentialStore();
        if ( OperatingSystem.IsMacOS() )
            return new KeychainCredentialStore();
        if ( OperatingSystem.IsLinux() )
            return new SecretServiceCredentialStore( SecretServiceCredentialStore.FindTool( File.Exists ) );
        return new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore );
    }
}

/// <summary>
/// A store whose platform calls are synchronous and always available: they run away from the calling thread, and a
/// failure of the platform becomes a <see cref="CredentialStoreException"/> without the secret.
/// </summary>
internal abstract class NativeCredentialStore : ICredentialStore
{
    public Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct ) => Task.FromResult( CredentialStoreAvailability.Available );

    public Task<string?> ReadAsync( CredentialIdentity identity, CancellationToken ct ) => Task.Run( () => Read( identity ), ct );

    public Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct ) => Task.Run( () => Write( identity, secret ), ct );

    public Task DeleteAsync( CredentialIdentity identity, CancellationToken ct ) => Task.Run( () => Delete( identity ), ct );

    protected abstract string? Read( CredentialIdentity identity );

    protected abstract void Write( CredentialIdentity identity, string secret );

    protected abstract void Delete( CredentialIdentity identity );

    /// <summary>The platform's refusal or failure, named by its code only.</summary>
    internal static CredentialStoreException Refused( int code ) => new( ZoteroDesktopErrors.CredentialStoreRefused, code );
}
