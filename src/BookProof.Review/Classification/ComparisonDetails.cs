namespace Vipl.BookProof.Review;

/// <summary>Read-only comparison evidence. Source ranges belong to the exact committed snapshots, never pending drafts.</summary>
public sealed record ComparisonObservation( ChangeAspect Aspect, ChangeEvidence Evidence, string Excerpt,
    InspectionSource? Original, InspectionSource? Revision, bool Suggested = false, InspectionRow? Finding = null )
{
    /// <summary>A footnote's reference in the Original, beside its note in <see cref="Original"/>.</summary>
    public InspectionSource? OriginalReference { get; init; }

    /// <summary>A footnote's reference in the Revision, beside its note in <see cref="Revision"/>.</summary>
    public InspectionSource? RevisionReference { get; init; }
}

public sealed record ComparisonDetails( CompareOptions Options, ImmutableArray<ComparisonObservation> Observations );
