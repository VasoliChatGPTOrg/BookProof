using Avalonia.VisualTree;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PositionStatusPresenter PositionIndicator => field ??= new( new PositionHost( this ) );

    internal Task PositionStatusTask => PositionIndicator.Pending;

    private sealed class PositionHost( StudioWindow window ) : IPositionStatusHost
    {
        public EditingSession Session => window.Session;

        public WorkspaceState State => window.State;

        public bool Suspended => window._closed || window._rendering.Suppressed || window._restoringLocations.Suppressed || window._capturingWorkspaceReading.Suppressed;

        public bool Writing => window.FileWriteInProgress;

        public bool PdfFocused => window.PdfFocused;

        public int PageCount => window._scan.PageCount;

        public int DelayMilliseconds => window.Options.Timing.PositionMilliseconds;

        public string NoPdf => PdfEvidenceText.NoPDFLoaded2;

        public bool UsesCode( BookSide side ) => window.Linked.ReadingInput( side ) == EditorView.Code;

        public bool Reading( BookSide side ) => window.Synchronizer.Reading.GetValueOrDefault( side );

        public Task<NavigationMap> MapAsync( CancellationToken ct ) => window.GetNavigationMapAsync( ct );

        public Task<ImmutableArray<string>> ReferencesAsync( BookSide side, string path, DocumentLocation location, CancellationToken ct )
        {
#if BOOKPROOF_REFERENCES
            return window.CanonicalReferencesAsync( side, path, location, ct );
#else
            return Task.FromResult( ImmutableArray<string>.Empty );
#endif
        }

        public ( string? Caption, string? Detail ) RenderedSheet( DocumentLocation location, bool reading ) => window.RenderedSheet( location, reading );

        public void Show( string text, string detail ) => window.SetPositionText( text, detail );

        public string? Failure( Exception exception, string context ) => window.OperationFailure( exception, ShellText.Document, context );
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
