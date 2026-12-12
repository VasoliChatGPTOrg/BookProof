namespace Vipl.BookProof.References;

public enum ReferenceProviderStatus
{
    /// <summary>The provider answered and its library can be read.</summary>
    Connected,

    /// <summary>Nothing answered at the provider's address.</summary>
    NotRunning,

    /// <summary>The application is running but its owner has not allowed other applications to read it.</summary>
    Disabled,

    /// <summary>The provider speaks a version of its interface this application does not read.</summary>
    Unsupported,

    /// <summary>Something answered, but not as the provider does.</summary>
    InvalidResponse,

    /// <summary>The provider refused the credential it was given: wrong, revoked or without read access. It is not sent again.</summary>
    Unauthorized,

    /// <summary>The provider asked this application to wait longer than it waits before asking again.</summary>
    Throttled
}

/// <summary>What a provider reported when asked; <paramref name="InstanceId"/> identifies the installation that answered.</summary>
public sealed record ReferenceProviderState( ReferenceProviderStatus Status, string? InstanceId = null );

/// <summary>A library of a provider: the reader's own or a group's. <paramref name="Id"/> is stable and namespaces its items.</summary>
public sealed record ReferenceLibraryInfo( string Id, string Name, bool Group );

public sealed record ReferenceCollection( string Library, string Key, string Name, string? Parent, int Items );

/// <summary>One page of a library, a collection or a search, in the provider's order.</summary>
public sealed record ReferenceQuery( string Library, string? Collection = null, string? Search = null, int Start = 0, int Limit = ReferenceQuery.MaximumPage )
{
    /// <summary>The most records one request asks a provider for.</summary>
    public const int MaximumPage = 100;
}

/// <summary>
/// The records of one page and how many the whole result has. <paramref name="Skipped"/> counts entries the provider
/// returned that are not bibliographic records with usable metadata.
/// </summary>
public sealed record ReferencePage( ImmutableArray<BibliographicItem> Items, int Total, int Start, int Skipped );

/// <summary>
/// A source of bibliographic records outside the project. Reading never changes the provider or the project; a record
/// enters a project only when a command adds its snapshot to the project's library.
/// </summary>
public interface IReferenceProvider
{
    Task<ReferenceProviderState> CheckAsync( CancellationToken ct = default );

    Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct = default );

    Task<ImmutableArray<ReferenceCollection>> CollectionsAsync( string library, CancellationToken ct = default );

    Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default );
}

/// <summary>The provider could not be read; <see cref="Status"/> says whether it is absent, closed to other applications or unreadable.</summary>
public sealed class ReferenceProviderException( ReferenceProviderStatus status, string message, Exception? inner = null ) : IOException( message, inner )
{
    public ReferenceProviderStatus Status { get; } = status;
}
