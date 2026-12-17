namespace Vipl.BookProof.Proofing;

public delegate Task ProofingTermAction( string source, int anchor, int active, string? fallback, Func<bool> current, CancellationToken token );

/// <summary>Window lifetime, live sources and platform services for the proofing editors.</summary>
public interface IProofingSettingsHost
{
    EditingSession Session { get; }
    ProofingResults Results { get; }
    PersonalProofingDictionary Personal { get; }
    bool Closed { get; }
    bool Writing { get; }
    string ContextChanged { get; }

    void Report( string status );

    ProofingProject? CaptureProject();

    bool Refused( string command );

    ( string Path, string Text )[] ReadRevision( Book book, string? path = null );

    Task RunAsync( Func<LatestOperation.Ticket, Task> operation );

    Task WithSelectionAsync( string command, ProofingTermAction action );

    Task<T> ShowAsync<T>( DialogView view );

    Task<string?> PickImportAsync( bool autocorrect );

    Task<ImmutableArray<byte>> ReadAsync( string path, CancellationToken token );

    Task<string?> SavePathAsync( string name );

    Task ExportAsync( string path, string language, IReadOnlyList<ProofingTerm> terms );

    Task RevealAsync( DocumentLocation location );

    void Refresh();

    void ResetScope();

    void ClearQueue();
}
