namespace Vipl.BookProof.Validation;

public sealed record DraftStyleInput( string Path, string Baseline, string Draft );

public sealed record PreparedDraft( Book Book, ImmutableArray<SourceFileTransformation> Transformations );

/// <summary>Optional document processing installed by the host before opening books.</summary>
public interface IDocumentStylePolicy
{
    ImmutableHashSet<string> ApprovedClasses( Book book, ValidationProfile profile );

    Task<PreparedDraft> PrepareAsync( Book book, ImmutableArray<DraftStyleInput> inputs, ValidationProfile profile, CancellationToken ct );
}

public static class DocumentStylePolicy
{
    private static IDocumentStylePolicy? _current;

    internal static IDocumentStylePolicy? Current => Volatile.Read( ref _current );

    public static void Register( IDocumentStylePolicy policy )
    {
        ArgumentNullException.ThrowIfNull( policy );
        if ( Interlocked.CompareExchange( ref _current, policy, null ) is { } previous && !ReferenceEquals( previous, policy ) )
        {
            throw new InvalidOperationException( nameof( IDocumentStylePolicy ) );
        }
    }
}
