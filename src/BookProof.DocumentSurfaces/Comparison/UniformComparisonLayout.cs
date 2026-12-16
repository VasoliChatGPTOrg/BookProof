using Avalonia.Threading;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Matches complete blocks off the UI thread and keeps the two panes aligned across width changes.</summary>
public sealed class UniformComparisonLayout( DocumentViews views,
    Func<bool> active,
    Func<Comparison?> comparisonForView,
    SuppressionScope restoring,
    SuppressionScope rendering,
    Func<BookSide, ReadingPosition?> read,
    Action<BookSide, ReadingPosition> restore,
    Action updateLayout ) : IDisposable
{
    private const int UniformPaperInset = 16;
    private static readonly BookSide[] TextComparisonSides = [ BookSide.Original, BookSide.Revision ];
    private bool _uniformWidthQueued;
    private bool _disposed;
    // Session: reset by Reset.
    private readonly LatestOperation _uniformMatchWork = new();
    private Comparison? _uniformMatchSource;
    private IReadOnlyList<( ReadingBlock Original, ReadingBlock Revision )>? _uniformPairs;

    public static DocumentPresentation Paper( UniformComparison settings ) => new()
    {
        Width = settings.ColumnWidth + 2 * UniformPaperInset,
        Left = UniformPaperInset,
        Right = UniformPaperInset
    };

    public void QueueLayout()
    {
        if ( _disposed || _uniformWidthQueued )
            return;
        _uniformWidthQueued = true;
        Dispatcher.UIThread.Post( () =>
        {
            _uniformWidthQueued = false;
            if ( _disposed || !active() )
                return;
            var panes = TextComparisonSides
                .Select( side => ( Side: side, Scroll: views[ side ].DesignScroll ) )
                .Where( pane => pane.Scroll is { Viewport.Width: > 0, Content: DocumentFlowPanel { ComparisonAlignment: not null } } &&
                    TopLevel.GetTopLevel( pane.Scroll ) is not null )
                .ToArray();
            if ( panes.Length == 0 )
                return;
            var width = Math.Floor( panes.Min( pane => pane.Scroll!.Viewport.Width ) );
            var flows = panes.Select( pane => ( DocumentFlowPanel ) pane.Scroll!.Content! ).ToArray();
            var changed = flows.Aggregate( ApplyUniformAlignment( flows ), ( any, flow ) => any | flow.SetSharedViewportWidth( width ) );
            if ( !changed || restoring.Suppressed || rendering.Suppressed )
                return;
            var anchors = panes.Where( pane => pane.Scroll!.Offset.Y > 0 )
                .Select( pane => read( pane.Side ) )
                .OfType<ReadingPosition>()
                .ToArray();
            if ( anchors.Length == 0 )
                return;
            using ( restoring.Enter() )
            {
                updateLayout();
                foreach ( var anchor in anchors )
                {
                    restore( anchor.Location.Side, anchor );
                }
            }
        },
            DispatcherPriority.Loaded );
    }

    private bool ApplyUniformAlignment( DocumentFlowPanel[] flows )
    {
        if ( flows.Length != 2 || comparisonForView() is not { } comparison )
            return flows[ 0 ].ComparisonAlignment!.Clear( flows[ 0 ] );
        if ( ReferenceEquals( comparison, _uniformMatchSource ) )
            return AlignMatchedPairs();
        _uniformMatchSource = comparison;
        _uniformPairs = null;
        _ = LoadUniformMatchesAsync( comparison );
        return AlignMatchedPairs();

        bool AlignMatchedPairs() => _uniformPairs is { } pairs && DesignAlignment.Align( flows[ 0 ], flows[ 1 ], pairs );
    }

    private Task LoadUniformMatchesAsync( Comparison comparison ) => _uniformMatchWork.RunAsync( async work =>
    {
        var pairs = await Task.Run( () => ReadingBlockMatches.Find( comparison, work.Token ), work.Token );
        if ( work.IsCurrent && !_disposed && ReferenceEquals( comparison, comparisonForView() ) )
        {
            _uniformPairs = pairs;
            QueueLayout();
        }
    } );

    public void Reset()
    {
        _uniformMatchWork.Cancel();
        _uniformMatchSource = null;
        _uniformPairs = null;
    }

    public void Dispose()
    {
        _disposed = true;
        _uniformMatchWork.Dispose();
    }
}
