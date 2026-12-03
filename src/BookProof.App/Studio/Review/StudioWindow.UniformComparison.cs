using Avalonia.Threading;
using Vipl.BookProof.App.Dialogs;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string UniformTypographyCommand = "uniform-typography";
    private const string UniformTypographySettingsCommand = "uniform-typography-settings";
    private const int UniformPaperInset = 16;
    private static readonly BookSide[] TextComparisonSides = [ BookSide.Original, BookSide.Revision ];
    private bool _uniformWidthQueued;
    private readonly LatestOperation _uniformMatchWork = new();
    private Comparison? _uniformMatchSource;
    private IReadOnlyList<( ReadingBlock Original, ReadingBlock Revision )>? _uniformPairs;

    private UniformComparison? ActiveUniformComparison =>
        State.Mode == WorkMode.Compare && State.UniformComparison.Enabled && ComparisonContentUnavailable() is null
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
            var changed = ApplyUniformAlignment( flows );
            foreach ( var flow in flows )
            {
                changed |= flow.SetSharedViewportWidth( width );
            }
            if ( !changed || _restoringLocations || _rendering )
                return;
            var anchors = panes.Where( pane => pane.Scroll!.Offset.Y > 0 )
                .Select( pane => ReadDesignViewport( pane.Side ) )
                .OfType<ReadingPosition>()
                .ToArray();
            if ( anchors.Length == 0 )
                return;
            _restoringLocations = true;
            try
            {
                UpdateLayout();
                foreach ( var anchor in anchors )
                {
                    RestoreDesignViewport( anchor.Location.Side, anchor );
                }
            }
            finally
            {
                _restoringLocations = false;
            }
        },
            DispatcherPriority.Loaded );
    }

    private bool ApplyUniformAlignment( DocumentFlowPanel[] flows )
    {
        if ( flows.Length != 2 || _liveComparison is not { } comparison )
            return flows[ 0 ].ComparisonAlignment!.Clear( flows[ 0 ] );
        if ( !ReferenceEquals( comparison, _uniformMatchSource ) )
        {
            _uniformMatchSource = comparison;
            _uniformPairs = null;
            _ = LoadUniformMatchesAsync( comparison );
        }
        return _uniformPairs is { } pairs && DesignAlignment.Align( flows[ 0 ], flows[ 1 ], pairs );
    }

    private Task LoadUniformMatchesAsync( Comparison comparison ) => _uniformMatchWork.RunAsync( async work =>
    {
        var pairs = await Task.Run( () => ReadingBlockMatches.Find( comparison, work.Token ), work.Token );
        if ( work.IsCurrent && !_closed && ReferenceEquals( comparison, _liveComparison ) )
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

    private void RegisterUniformComparisonCommands()
    {
        _commandRouter.Register( UniformTypographyCommand,
            () => ChangeUniformComparisonAsync( State.UniformComparison with
            {
                Enabled = !State.UniformComparison.Enabled
            } ),
            UniformComparisonUnavailable );
        _commandRouter.Register( UniformTypographySettingsCommand, EditUniformComparisonAsync, UniformComparisonUnavailable );
    }

    private string? UniformComparisonUnavailable() =>
        ComparisonContentUnavailable() ?? ( State.Mode == WorkMode.Compare ? null : UiText.UniformTypographyRequiresCompare );

    private async Task EditUniformComparisonAsync()
    {
        var state = State;
        var dialog = new UniformComparisonDialog( state.UniformComparison );
        var settings = await dialog.ShowDialog<UniformComparison?>( this );
        if ( settings is not null && !_closed && ReferenceEquals( state, State ) )
        {
            await ChangeUniformComparisonAsync( settings );
        }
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
        await RefreshLiveAsync( false );
    }
}
