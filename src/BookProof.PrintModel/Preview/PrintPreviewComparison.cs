namespace Vipl.BookProof.PrintModel;

/// <summary>What the print of the Revision is compared with: the print of the Original, or its own print with the profile before the last change.</summary>
public enum PrintComparisonBasis
{
    /// <summary>The Original laid out with the same profile: what the revision changed in the print.</summary>
    Original,

    /// <summary>The Revision laid out with the profile as it was before its last change: what that change did to the print.</summary>
    EarlierProfile
}

/// <summary>
/// The before and after comparison of two prints (#591), page by page: the pages at the same position whose laid-out text
/// differs, and the pages one print has beyond the other. Both prints come from the same engine as the output, so the
/// comparison shows nothing an export would not write. It reads the two prints and changes neither.
/// </summary>
public sealed class PrintComparison
{
    private readonly ImmutableHashSet<int> _changed;

    private PrintComparison( int beforePageCount, int afterPageCount, ImmutableArray<int> changedPages )
    {
        BeforePageCount = beforePageCount;
        AfterPageCount = afterPageCount;
        ChangedPages = changedPages;
        _changed = [ .. changedPages ];
    }

    public int BeforePageCount { get; }

    public int AfterPageCount { get; }

    /// <summary>The zero-based positions, in order, whose page differs or stands in one print only.</summary>
    public ImmutableArray<int> ChangedPages { get; }

    /// <summary>Whether the two prints have the same pages with the same text.</summary>
    public bool Same => ChangedPages.IsEmpty;

    /// <summary>
    /// What the print of the Revision can be compared with: the Original wherever the project has one, since showing what
    /// the revision changed is what the project is for, otherwise the profile before its last change; null when there is neither.
    /// </summary>
    public static PrintComparisonBasis? BasisFor( bool hasOriginal, bool hasEarlierProfile ) =>
        hasOriginal ? PrintComparisonBasis.Original
        : hasEarlierProfile ? PrintComparisonBasis.EarlierProfile
        : null;

    /// <summary>Compares two prints by the text laid out on each page, in reading order; a page is the same only where its text is the same, character for character.</summary>
    /// <param name="beforePages">The text of each page of the print the other is compared with.</param>
    /// <param name="afterPages">The text of each page of the print of the Revision as it stands.</param>
    public static PrintComparison Create( IReadOnlyList<string> beforePages, IReadOnlyList<string> afterPages )
    {
        ArgumentNullException.ThrowIfNull( beforePages );
        ArgumentNullException.ThrowIfNull( afterPages );
        var changed = Enumerable.Range( 0, Math.Max( beforePages.Count, afterPages.Count ) )
            .Where( page => page >= beforePages.Count || page >= afterPages.Count || !string.Equals( beforePages[ page ], afterPages[ page ], StringComparison.Ordinal ) )
            .ToImmutableArray();
        return new( beforePages.Count, afterPages.Count, changed );
    }

    /// <summary>Whether the page at a zero-based position differs between the prints or stands in one of them only.</summary>
    public bool Differs( int page ) => _changed.Contains( page );

    /// <summary>Whether any page on a side of a sheet differs; a blank place differs nowhere.</summary>
    public bool Differs( PrintSheetSide side )
    {
        ArgumentNullException.ThrowIfNull( side );
        return side.Pages.Any( page => page is { } position && Differs( position ) );
    }
}
