using Avalonia.Threading;
using Avalonia.VisualTree;
using BookProof.App.Dialogs;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string UniformTypographyCommand = "uniform-typography";
    private const string UniformTypographySettingsCommand = "uniform-typography-settings";
    private const int UniformPaperInset = 16;
    private static readonly BookSide[] TextComparisonSides = [ BookSide.Original, BookSide.Revision ];
    private bool _uniformWidthQueued;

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
                .Where( pane => pane.Scroll is { Viewport.Width: > 0, Content: DocumentFlowPanel } && pane.Scroll.GetVisualRoot() is not null )
                .ToArray();
            if ( panes.Length == 0 )
                return;
            var width = Math.Floor( panes.Min( pane => pane.Scroll!.Viewport.Width ) );
            var anchors = new List<ReadingPosition>();
            foreach ( var ( side, scroll ) in panes )
            {
                var flow = ( DocumentFlowPanel ) scroll!.Content!;
                if ( flow.SetSharedViewportWidth( width ) && scroll.Offset.Y > 0 && ReadDesignViewport( side ) is { } anchor )
                {
                    anchors.Add( anchor );
                }
            }
            if ( anchors.Count == 0 || _restoringLocations || _rendering )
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
        await RefreshLiveAsync( false );
    }
}
