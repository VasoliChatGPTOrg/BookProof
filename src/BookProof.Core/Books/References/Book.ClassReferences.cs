namespace Vipl.BookProof.Core;

public sealed partial class Book
{
    private readonly ClassReferenceIndex _classReferences = new();

    internal ImmutableDictionary<string, ImmutableArray<byte>> CaptureSourceResources( CancellationToken ct )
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

    internal ClassReferenceIndex.Snapshot ClassReferences( CancellationToken ct )
        => _classReferences.Refresh( CaptureSourceResources( ct ), PackagePath, ClassDocumentPaths(), ct );

    internal ClassReferenceIndex.Snapshot? CaptureClassReferences( ImmutableDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
        => _classReferences.Capture( resources, PackagePath, ClassDocumentPaths(), ct );

    internal void RestoreClassReferences( ClassReferenceIndex.Snapshot? snapshot ) => _classReferences.Restore( snapshot );

    private ImmutableHashSet<string> ClassDocumentPaths() => AllDocuments.Select( document => document.Path ).ToImmutableHashSet( StringComparer.Ordinal );
}
