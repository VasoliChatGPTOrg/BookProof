using Avalonia.VisualTree;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PositionStatusPresenter PositionIndicator => field ??= _owned.Add( new PositionStatusPresenter( new PositionHost( this ) ) );

    internal Task PositionStatusTask => PositionIndicator.Pending;

    private sealed class PositionHost( StudioWindow window ) : FeatureHost( window ), IPositionStatusHost
    {
        public bool Suspended => Window._closed || Window._rendering.Suppressed || Window._restoringLocations.Suppressed || Window._capturingWorkspaceReading.Suppressed;

        public int DelayMilliseconds => Window.Options.Timing.PositionMilliseconds;

        public string NoPdf => PdfEvidenceText.NoPDFLoaded2;

        public bool UsesCode( BookSide side ) => Window.Linked.ReadingInput( side ) == EditorView.Code;

        public Task<NavigationMap> MapAsync( CancellationToken ct ) => Window.GetNavigationMapAsync( ct );

        public Task<ImmutableArray<string>> ReferencesAsync( BookSide side, string path, DocumentLocation location, CancellationToken ct )
        {
#if BOOKPROOF_REFERENCES
            return Window.ReferenceMarks.LabelsAsync( side, path, location, ct );
#else
            return Task.FromResult( ImmutableArray<string>.Empty );
#endif
        }

        public ( string? Caption, string? Detail ) RenderedSheet( DocumentLocation location, bool reading ) => Window.RenderedSheet( location, reading );

        public ( string? Caption, string? Detail ) Progress() => Window.ActiveWorkspace.Kind == WorkspaceKind.Reading && Window.Reader.Progress() is { } progress
            ? ( UiText.Format( ReadingText.ProgressPercent, progress.Percent ), UiText.Format( ReadingText.ReadingProgressStatus, progress.Percent, progress.Path ) )
            : default;

        public void BookPlaceReached()
        {
            Window.Contents.Follow();
            Window.Reader.ShowReadingProgress();
        }

        public void Show( string text, string detail ) => Window.SetPositionText( text, detail );

        public string? Failure( Exception exception, string context ) => Window.OperationFailure( exception, ShellText.Document, context );
    }

    private void SetPositionText( string text, string detail )
    {
        PositionStatus.MaxWidth = Bounds.Width < Options.Window.CompactStatusBreakpoint ? Options.Window.CompactStatusWidth : Options.Window.FullStatusWidth;
        PositionStatus.Text = text;
        PositionStatus.IsVisible = text.Length > 0;
        Describe( PositionStatus, text, detail );
    }

    private ( string? Caption, string? Detail ) RenderedSheet( DocumentLocation location, bool reading )
    {
        if ( location.BlockIndex is not { } index || !Views[ location.Side ].TryGetLaidOutDesignBlock( ( location.Path, index ), out var target )
            || target.GetVisualAncestors().OfType<DocumentFlowPanel>().FirstOrDefault() is not { } flow )
            return default;
        var y = reading ? target.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()?.Offset.Y ?? 0 : target.TranslatePoint( default, flow )?.Y ?? 0;
        return flow.SheetAt( y ) is { } sheet
            ? ( UiText.Format( UiText.RenderedSheetPosition, sheet, flow.PageCount ), UiText.Format( UiText.RenderedSheetPositionDetail, sheet, flow.PageCount ) )
            : ( null, UiText.ContinuousPositionDetail );
    }
}
