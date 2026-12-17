namespace Vipl.BookProof.BookModel;

/// <summary>
/// How often each class is referenced in the book's XHTML, inline SVG and embedded stylesheets, and the resources whose
/// references could not be read, which may reference any class.
/// </summary>
public sealed record ClassUsage( ImmutableDictionary<string, int> Counts, ImmutableArray<string> UncertainResources );

public sealed partial class Book
{
    private readonly ClassReferenceIndex _classReferences = new();

    public ImmutableDictionary<string, ImmutableArray<byte>> CaptureSourceResources( CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var resources = Resources.Snapshot();
        foreach ( var document in AllDocuments.Where( document => document.Dirty ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( resources.ContainsKey( document.Path ) )
            {
                resources = resources.SetItem( document.Path, document.SerializeUtf8() );
            }
        }
        return resources;
    }

    /// <summary>The class references of the book as it stands now, uncommitted document edits included.</summary>
    public ClassUsage ReadClassUsage( CancellationToken ct )
    {
        var references = ClassReferences( ct );
        return new( references.Counts, references.UncertainResources );
    }

    internal ClassReferenceIndex.Snapshot ClassReferences( CancellationToken ct )
        => _classReferences.Refresh( CaptureSourceResources( ct ), PackagePath, ClassDocumentPaths(), ct );

    internal ClassReferenceIndex.Snapshot? CaptureClassReferences( ImmutableDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
        => _classReferences.Capture( resources, PackagePath, ClassDocumentPaths(), ct );

    internal void RestoreClassReferences( ClassReferenceIndex.Snapshot? snapshot ) => _classReferences.Restore( snapshot );

    private ImmutableHashSet<string> ClassDocumentPaths() => AllDocuments.Select( document => document.Path ).ToImmutableHashSet( StringComparer.Ordinal );
}
