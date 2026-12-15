using Avalonia.Threading;
using Vipl.BookProof.Review;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string UniformTypographyCommand = ComparisonTools.Uniform;
    private const string UniformTypographySettingsCommand = ComparisonTools.Settings;
    private const int UniformPaperInset = 16;
    private static readonly BookSide[] TextComparisonSides = [ BookSide.Original, BookSide.Revision ];
    private bool _uniformWidthQueued;
    // Session: reset by ResetUniformMatches.
    private readonly LatestOperation _uniformMatchWork = new();
    private Comparison? _uniformMatchSource;
    private IReadOnlyList<( ReadingBlock Original, ReadingBlock Revision )>? _uniformPairs;

    private UniformComparison? ActiveUniformComparison =>
        State is { Mode: WorkMode.Compare, UniformComparison.Enabled: true } && ComparisonContentUnavailable() is null
            ? State.UniformComparison : null;

    private double? UniformZoomFor( BookSide side, string path ) =>
        ActiveUniformComparison is { } uniform && State.ViewFor( side, path ).Editor != EditorView.Code && Session.BookFor( side )?.FindDocument( path ) is not null
            ? uniform.Zoom : null;

    private static DocumentPresentation UniformPaper( UniformComparison settings ) => new()
    {
        Width = settings.ColumnWidth + 2 * UniformPaperInset,
        Left = UniformPaperInset,
        Right = UniformPaperInset
    };

    private void QueueUniformComparisonWidth()
    {
        if ( _uniformWidthQueued )
            return;
        _uniformWidthQueued = true;
        Dispatcher.UIThread.Post( () =>
        {
            _uniformWidthQueued = false;
            if ( _closed || ActiveUniformComparison is null )
                return;
            var panes = TextComparisonSides
                .Select( side => ( Side: side, Scroll: Views[ side ].DesignScroll ) )
                .Where( pane => pane.Scroll is { Viewport.Width: > 0, Content: DocumentFlowPanel { ComparisonAlignment: not null } } &&
                    TopLevel.GetTopLevel( pane.Scroll ) is not null )
                .ToArray();
            if ( panes.Length == 0 )
                return;
            var width = Math.Floor( panes.Min( pane => pane.Scroll!.Viewport.Width ) );
            var flows = panes.Select( pane => ( DocumentFlowPanel ) pane.Scroll!.Content! ).ToArray();
            var changed = flows.Aggregate( ApplyUniformAlignment( flows ), ( any, flow ) => any | flow.SetSharedViewportWidth( width ) );
            if ( !changed || _restoringLocations.Suppressed || _rendering.Suppressed )
                return;
            var anchors = panes.Where( pane => pane.Scroll!.Offset.Y > 0 )
                .Select( pane => ReadDesignViewport( pane.Side ) )
                .OfType<ReadingPosition>()
                .ToArray();
            if ( anchors.Length == 0 )
                return;
            using ( _restoringLocations.Enter() )
            {
                UpdateLayout();
                foreach ( var anchor in anchors )
                {
                    RestoreDesignViewport( anchor.Location.Side, anchor );
                }
            }
        },
            DispatcherPriority.Loaded );
    }

    private bool ApplyUniformAlignment( DocumentFlowPanel[] flows )
    {
        if ( flows.Length != 2 || LiveComparison is not { } comparison )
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
        if ( work.IsCurrent && !_closed && ReferenceEquals( comparison, LiveComparison ) )
        {
            _uniformPairs = pairs;
            QueueUniformComparisonWidth();
        }
    } );

    private void ResetUniformMatches()
    {
        _uniformMatchWork.Cancel();
        _uniformMatchSource = null;
        _uniformPairs = null;
    }

    private async Task<UniformComparison?> EditUniformComparisonAsync( UniformComparison original )
    {
        var settings = await DialogViewWindow.ShowAsync<UniformComparison?>( this, new DialogViewWindow( new UniformComparisonDialog( original ) ) );
        return _closed ? null : settings;
    }

    private async Task ChangeUniformComparisonAsync( UniformComparison settings )
    {
        if ( settings == State.UniformComparison )
            return;
        CaptureWorkspaceReading();
        State.UniformComparison = settings;
        if ( !settings.Enabled )
        {
            ResetUniformMatches();
        }
        await RefreshAfterDraftEditAsync();
    }
}
