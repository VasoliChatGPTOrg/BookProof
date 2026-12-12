namespace Vipl.BookProof.Findings;

/// <summary>What a person asks to do with a finding: apply its correction, or ignore it.</summary>
public enum FindingAction
{
    Correct, Ignore
}

/// <summary>Why a finding cannot be corrected or ignored from where it was asked.</summary>
public enum FindingRefusal
{
    /// <summary>The active pane is the read-only original or the PDF, or the finding lies in the original.</summary>
    ReadOnly,

    /// <summary>The finding belongs to an outdated result or to another session.</summary>
    Stale,

    /// <summary>The finding was already accepted or ignored.</summary>
    Resolved,

    /// <summary>The finding offers no correction; its source only reports it.</summary>
    NotCorrectable
}

/// <summary>Where a correction would start: the active book side and whether the active view is read-only, such as the PDF.</summary>
public readonly record struct FindingTarget( BookSide Side, bool ReadOnly )
{
    /// <summary>Whether this is the editable canonical revision, the only target corrections and ignores apply to.</summary>
    public bool Editable => Side == BookSide.Revision && !ReadOnly;
}

/// <summary>
/// The explicit capability of a finding: corrections and ignores start only from the editable revision, only for an open
/// finding, and a correction only for a finding that offers one. Every refusal names its reason.
/// </summary>
public static class FindingCapability
{
    /// <summary>The refusal of every finding from <paramref name="target"/> when it is not the editable revision, otherwise null.</summary>
    public static FindingRefusal? TargetRefusal( FindingTarget target ) => target.Editable ? null : FindingRefusal.ReadOnly;

    /// <summary>The first reason that refuses <paramref name="action"/> for a current <paramref name="finding"/>, or null.</summary>
    public static FindingRefusal? Refusal( Finding finding, FindingTarget target, FindingAction action )
    {
        if ( TargetRefusal( target ) is { } refused )
            return refused;
        if ( finding.Anchor.Side != BookSide.Revision )
            return FindingRefusal.ReadOnly;
        if ( finding.Resolution != FindingResolution.Open )
            return FindingRefusal.Resolved;
        return action == FindingAction.Correct && !finding.Correctable ? FindingRefusal.NotCorrectable : null;
    }
}

/// <summary>Previous and next over a listed result, shared by the Problems panel, the Validation ribbon and the proofing queue.</summary>
public static class FindingNavigation
{
    /// <summary>
    /// The index of the next eligible item after <paramref name="current"/>, or before it when <paramref name="direction"/> is
    /// negative, wrapping at either end; without a current item it starts at the first or the last. Null when none is eligible.
    /// </summary>
    public static int? Step( int count, int current, int direction, Func<int, bool> eligible )
    {
        if ( count == 0 )
            return null;
        var step = direction < 0 ? - 1 : 1;
        var index = current < 0 || current >= count ? step < 0 ? count : - 1 : current;
        for ( var visited = 0; visited < count; visited ++ )
        {
            index = ( index + step + count ) % count;
            if ( eligible( index ) )
                return index;
        }
        return null;
    }
}
