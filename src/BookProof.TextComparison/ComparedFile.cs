namespace Vipl.BookProof.TextComparison;

public sealed record ComparedFile( BookSide Side, string Path );

public sealed partial record Comparison
{
    /// <summary>The source anchoring a hunk: removed text belongs to Original, other hunks to Revision.</summary>
    public ComparedFile? FileOf( TextChange change )
    {
        var original = change.Category == ChangeKind.Removed;
        var path = ( original ? Before : After ).SourceDocumentAt( original ? change.BeforeStart : change.AfterStart );
        return path is null ? null : new( original ? BookSide.Original : BookSide.Revision, path );
    }
}
