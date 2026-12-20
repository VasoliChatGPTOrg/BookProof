namespace Vipl.BookProof.ReviewEngine;

public enum ReviewBatchScope
{
    SelectedFile, VisibleQueue, WholeBook, SelectedChanges
}

public sealed record ReviewBatchTarget( TextChange Change, ComparedFile? File, bool AlreadyReviewed );

public sealed record ReviewBatchFile( ComparedFile? File, int Changes, int NewDecisions );

/// <summary>One immutable set of hunks captured under the explicitly approved comparison scope.</summary>
public sealed record ReviewBatchPreview( long Version, CompareOptions Options, ReviewBatchScope Scope, ComparedFile? File,
    int TotalChanges, ImmutableArray<ReviewBatchTarget> Targets )
{
    public int NewDecisions => Targets.Count( target => !target.AlreadyReviewed );

    public int ExcludedChanges => TotalChanges - Targets.Length;

    public ImmutableArray<ReviewBatchFile> Files => [ .. Targets
        .GroupBy( target => target.File )
        .Select( group => new ReviewBatchFile( group.Key, group.Count(), group.Count( target => !target.AlreadyReviewed ) ) )
        .OrderBy( group => group.File is null )
        .ThenBy( group => group.File?.Side )
        .ThenBy( group => group.File?.Path, StringComparer.Ordinal ) ];
}

public sealed record ReviewBatchResult( int NewDecisions, int AlreadyReviewed );
