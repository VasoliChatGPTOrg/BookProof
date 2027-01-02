using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Synchronization.Localization;

namespace Vipl.BookProof.Synchronization;

/// <summary>Moves the current book and scan views without exposing their rendering controls to the planner.</summary>
public interface ISyncFollowers
{
    EditingSession Session { get; }

    List<Task> MoveBooks( IReadOnlyList<NavigationTarget> targets, ReadingPosition? reading, List<string> messages, CancellationToken ct );

    Task MovePdfAsync( int page, bool smooth, CancellationToken ct );

    /// <summary>
    /// Marks the lines of a passage on the shown scan page and brings them into view, or removes the marks when the place is not known.
    /// Returns false when nothing could be marked, so only the page is shown.
    /// </summary>
    Task<bool> MarkPassageAsync( ScanPassage? passage, CancellationToken ct );
}

/// <summary>The positions a synchronization moves other sources to, the PDF page it shows and why any member stays put.</summary>
public sealed record SyncPlan( IReadOnlyList<NavigationTarget> Targets, int? PdfPage, IReadOnlyList<SyncNotice> Messages )
{
    /// <summary>The place of the leader's passage on the scan page, when a caret or a word of the scan leads and the page's text is matched (#740).</summary>
    public ScanPassage? Passage { get; init; }

    /// <summary>
    /// Start the followers together, from the leader's <paramref name="reading"/> place unless a caret leads. Rebuilding a book pane can retire the session before
    /// the scan moves.
    /// </summary>
    public async Task<string?> ApplyAsync( ISyncFollowers followers, ReadingPosition? reading, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var session = followers.Session;
        var messages = Messages.Select( Describe ).ToList();
        var motions = followers.MoveBooks( Targets, reading, messages, ct );
        ct.ThrowIfCancellationRequested();
        if ( ReferenceEquals( followers.Session, session ) && PdfPage is { } page && page != session.Project.PdfPage )
        {
            session.ShowPdfPage( page );
            motions.Add( followers.MovePdfAsync( page, session.Workspace.SmoothSync, ct ) );
        }

        await Task.WhenAll( motions ).WaitAsync( ct );
        ct.ThrowIfCancellationRequested();
        if ( !ReferenceEquals( followers.Session, session ) )
            return null;
        // A reader who scrolls is at no passage, so the marks of the last one stay.
        var marked = reading is null && ( Passage is not null || PdfPage is not null ) && await followers.MarkPassageAsync( Passage, ct );
        ct.ThrowIfCancellationRequested();
        if ( !ReferenceEquals( followers.Session, session ) )
            return null;
        return messages.Count > 0
            ? string.Join( " · ", messages )
            : marked ? SynchronizationText.SyncPassageMarked : SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors;
    }

    private static string Describe( SyncNotice notice ) => notice switch
    {
        SyncNotice.NoOriginalAnchor => SynchronizationText.SyncNoOriginalAnchor,
        SyncNotice.NoRevisionAnchor => SynchronizationText.SyncNoRevisionAnchor,
        SyncNotice.PdfTextUnmatched => SynchronizationText.SyncPdfTextUnmatched,
        SyncNotice.NoPdfMarker => SynchronizationText.SyncNoPdfMarker,
        SyncNotice.NeedsPdfCalibration => SynchronizationText.SyncNeedsPdfCalibration,
        _ => throw new ArgumentOutOfRangeException( nameof( notice ) )
    };
}
