using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Synchronization;

/// <summary>Shares the current map across synchronization, status and navigation requests on one dispatcher.</summary>
public sealed class NavigationMapCache( Func<EditingSession> currentSession, Func<PdfTextLayer?> pdfLayer, Func<bool> closed ) : IDisposable
{
    // Session: reset by Retire.
    private readonly LatestOperation _navigationMapWork = new();
    private NavigationInput? _navigationBefore, _navigationAfter;
    private PdfTextLayer? _navigationPdf;
    private bool _disposed;

    private static bool SameNavigationInput( NavigationInput? a, NavigationInput? b ) => a is null || b is null ? a == b :
        a.Name == b.Name && a.Documents.SequenceEqual( b.Documents ) && ReferenceEquals( a.Resources, b.Resources );

    /// <summary>
    /// The navigation map of the current books and valid drafts. Synchronization, position status and change navigation wait
    /// for one background build: cancelling any of them leaves the build running, so a book that takes seconds to map still
    /// synchronizes while its panes keep scrolling. Only new inputs or closing the books retire a build.
    /// </summary>
    public async Task<NavigationMap> GetAsync( CancellationToken ct, Action? waiting = null )
    {
        while ( true )
        {
            ct.ThrowIfCancellationRequested();
            // A closed window has retired its map; work that resumes afterwards stops instead of building another.
            if ( _disposed || closed() )
            {
                throw new OperationCanceledException( ct );
            }

            var build = CurrentBuild();
            if ( !build.IsCompleted )
            {
                waiting?.Invoke();
            }

            try
            {
                var map = await build.WaitAsync( ct );
                if ( ReferenceEquals( build, Build ) )
                    return map;
            }
            catch ( OperationCanceledException ) when ( !ct.IsCancellationRequested && !ReferenceEquals( build, Build ) )
            {
                // A newer input retired this build while another consumer still needs a map.
            }
        }
    }

    private Task<NavigationMap> CurrentBuild()
    {
        var session = currentSession();
        var before = Capture( BookSide.Original );
        var after = Capture( BookSide.Revision );
        var pdf = pdfLayer();
        if ( Build is { IsFaulted: false, IsCanceled: false } current && SameNavigationInput( before, _navigationBefore ) && SameNavigationInput( after, _navigationAfter )
            && ReferenceEquals( pdf, _navigationPdf ) )
            return current;
        Retire();
        var work = _navigationMapWork.Begin().Token;
        _navigationBefore = before;
        _navigationAfter = after;
        _navigationPdf = pdf;
        return Build = Task.Run( () => new NavigationMap( before, after, pdf, work ), work );
        NavigationInput? Capture( BookSide side ) => session.BookFor( side ) is { } book ? NavigationInput.Capture( book, session.Buffers.Where( b => b.Side == side ) ) : null;
    }

    /// <summary>The navigation map build that synchronization currently waits for, if any.</summary>
    public Task<NavigationMap>? Build { get; private set; }

    /// <summary>Cancels the current map build and disposes its map once the build has finished; callers waiting for it build again.</summary>
    public void Retire()
    {
        if ( Build is not { } build )
            return;
        Build = null;
        _navigationBefore = _navigationAfter = null;
        _navigationPdf = null;
        _navigationMapWork.Cancel();
        _ = build.ContinueWith( finished =>
        {
            if ( finished.IsCompletedSuccessfully )
            {
                finished.Result.Dispose();
            }
        },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default );
    }

    public void Dispose()
    {
        _disposed = true;
        Retire();
        _navigationMapWork.Dispose();
    }
}
