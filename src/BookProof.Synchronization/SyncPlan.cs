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
}

/// <summary>The positions a synchronization moves other sources to, the PDF page it shows and why any member stays put.</summary>
public sealed record SyncPlan( IReadOnlyList<NavigationTarget> Targets, int? PdfPage, IReadOnlyList<SyncNotice> Messages )
{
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
        return messages.Count == 0 ? SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors : string.Join( " · ", messages );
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
