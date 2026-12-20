using Vipl.BookProof.Zotero.Localization;

namespace Vipl.BookProof.Zotero;

/// <summary>Whether a credential store can keep a secret after the application closes, and if not, why.</summary>
public enum CredentialStoreAvailability
{
    /// <summary>The platform's protected credential storage is in use.</summary>
    Available,

    /// <summary>The platform offers this build no protected credential storage: the browser, Android, iOS or another system.</summary>
    NoPlatformStore,

    /// <summary>Linux without a Secret Service on the session bus, or without the <c>secret-tool</c> client that reaches it.</summary>
    SecretServiceMissing
}

/// <summary>
/// The identity of one secret: the service that uses it, such as one reference provider, and the account it belongs to.
/// Two identities that differ in either part never read, replace or remove each other's secret. Both parts are short
/// invariant ASCII names without the separator, so a qualified name can never be read as another identity.
/// </summary>
public sealed record CredentialIdentity
{
    /// <summary>The product prefix every stored secret carries, so BookProof never touches another application's secrets.</summary>
    public const string Product = "BookProof";

    /// <summary>The separator of the parts of a qualified name; no part may contain it.</summary>
    public const char Separator = '/';

    /// <summary>The longest service or account name; platform stores limit the length of a target name.</summary>
    public const int MaximumPartLength = 64;

    public CredentialIdentity( string service, string account )
    {
        Service = Validated( service, nameof( service ) );
        Account = Validated( account, nameof( account ) );
    }

    public string Service { get; }

    public string Account { get; }

    /// <summary>The name under which a platform store keeps the secret, for example <c>BookProof/zotero-web-api/api-key</c>.</summary>
    public string QualifiedName => string.Join( Separator, Product, Service, Account );

    private static string Validated( string part, string parameter )
    {
        if ( part.Length is 0 or > MaximumPartLength || !part.All( IsNameCharacter ) )
        {
            throw new ArgumentException( ZoteroErrors.CredentialIdentityInvalid, parameter );
        }

        return part;
    }

    private static bool IsNameCharacter( char character ) => char.IsAsciiLetterOrDigit( character ) || character is '-' or '_' or '.';
}

/// <summary>
/// Keeps secrets the reader entered, such as an API key, in the platform's protected credential storage. Nothing else in
/// the application keeps a secret: none is ever written to a project, a book, a workspace definition, a preference file,
/// a log or a message. A store that is not <see cref="CredentialStoreAvailability.Available"/> keeps nothing, and its
/// callers keep a secret for the session only and say so; they never fall back to weaker storage.
/// </summary>
public interface ICredentialStore
{
    /// <summary>
    /// Whether secrets can be kept. Checking may ask the platform once, away from the calling thread; it never shows a
    /// prompt and never reads a secret.
    /// </summary>
    Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct );

    /// <summary>The secret kept under <paramref name="identity"/>, or null when none is.</summary>
    /// <exception cref="CredentialStoreException">The store refused access or failed.</exception>
    Task<string?> ReadAsync( CredentialIdentity identity, CancellationToken ct );

    /// <summary>Keeps <paramref name="secret"/> under <paramref name="identity"/>, replacing a secret kept there before.</summary>
    /// <exception cref="CredentialStoreException">The store refused access, is unavailable or failed; nothing was kept.</exception>
    Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct );

    /// <summary>Removes the secret kept under <paramref name="identity"/>; removing one that is not there does nothing.</summary>
    /// <exception cref="CredentialStoreException">The store refused access or failed.</exception>
    Task DeleteAsync( CredentialIdentity identity, CancellationToken ct );
}

/// <summary>The platform's credential store refused access, timed out or failed. The message never contains a secret.</summary>
/// <param name="platformCode">The platform's status or exit code, when it gave one.</param>
public sealed class CredentialStoreException( string message, int? platformCode = null, Exception? innerException = null ) : Exception( message, innerException )
{
    public int? PlatformCode { get; } = platformCode;
}

/// <summary>
/// The store of a platform without protected credential storage. It keeps nothing: reading finds nothing, removing has
/// nothing to remove, and writing is refused rather than kept anywhere less safe.
/// </summary>
public sealed class UnavailableCredentialStore( CredentialStoreAvailability reason ) : ICredentialStore
{
    public CredentialStoreAvailability Reason { get; } = reason == CredentialStoreAvailability.Available
        ? throw new ArgumentOutOfRangeException( nameof( reason ) ) : reason;

    public Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct ) => Task.FromResult( Reason );

    public Task<string?> ReadAsync( CredentialIdentity identity, CancellationToken ct ) => Task.FromResult<string?>( null );

    public Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct ) =>
        Task.FromException( new CredentialStoreException( ZoteroErrors.CredentialStoreUnavailable ) );

    public Task DeleteAsync( CredentialIdentity identity, CancellationToken ct ) => Task.CompletedTask;
}
