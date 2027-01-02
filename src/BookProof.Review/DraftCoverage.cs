namespace Vipl.BookProof.Review;

/// <summary>What the comparison that the review shows has of the drafts of the revision (#739).</summary>
public enum DraftCoverage
{
    /// <summary>There are no drafts.</summary>
    None,

    /// <summary>Drafts wait that the comparison does not have yet.</summary>
    Waiting,

    /// <summary>The comparison has every draft in it.</summary>
    Compared
}
