using Avalonia.Automation;
using System.Globalization;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal Func<SourceViewChoice, Task<SourceViewChoice?>>? SourceViewDialogOverride;

    private async Task EditSourceViewAsync()
    {
        if ( CommandUnavailable( "source-view-preferences" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var side = State.ActiveSide;
        var path = State.ActivePath!;
        var view = State.ViewFor( side, path );
        var current = new SourceViewChoice( view.SourceFontSize,
            view.SourceZoom,
            State.StackedSplits.GetValueOrDefault( side ),
            view.ShowSourceOverview,
            view.SourceWordWrap,
            view.SourceIndentationSize,
            view.SourceTabsToSpaces,
            view.SourceFolding,
            view.SourceIndentationGuides,
            view.SourceMatchBrackets );
        var choice = SourceViewDialogOverride is not null ? await SourceViewDialogOverride( current ) : await new SourceViewDialog( current ).ShowDialog<SourceViewChoice?>( this );
        if ( choice is null || _closed )
            return;
        CaptureWorkspaceReading();
        view.SourceFontSize = double.IsFinite( choice.FontSize ) ? Math.Clamp( choice.FontSize, 8, 72 ) : 13;
        view.SourceZoom = double.IsFinite( choice.Zoom ) ? Math.Clamp( choice.Zoom, .1, 5 ) : 1;
        view.ShowSourceOverview = choice.Overview;
        view.SourceWordWrap = choice.WordWrap;
        view.SourceIndentationSize = Math.Clamp( choice.IndentationSize, 2, 8 );
        view.SourceTabsToSpaces = choice.TabsToSpaces;
        view.SourceFolding = choice.Folding;
        view.SourceIndentationGuides = choice.Guides;
        view.SourceMatchBrackets = choice.MatchBrackets;
        State.StackedSplits[ side ] = choice.Stacked;
        await RefreshLiveAsync( false );
        GlobalStatus.Text = UiText.CodeAndSplitViewPreferencesUpdated;
    }

    internal Func<DocumentPresentation, double, Task<PresentationChoice?>>? PresentationDialogOverride;

    private async Task EditPresentationAsync( bool reset )
    {
        if ( CommandUnavailable( "document-view-preferences" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var side = State.ActiveSide;
        var paper = DocumentPresentation.Normalize( State.PresentationFor( side ) );
        var zoom = State.ViewFor( side, State.ActivePath! ).Zoom;
        var choice = reset ? new PresentationChoice( new(), 1 ) : PresentationDialogOverride is not null ? await PresentationDialogOverride( paper, zoom ) : await new PresentationDialog( paper, zoom ).ShowDialog<PresentationChoice?>( this );
        if ( choice is null || _closed )
            return;
        CaptureWorkspaceReading();
        State.Presentations[ side ] = DocumentPresentation.Normalize( choice.Paper );
        foreach ( var resource in Session.BookFor( side )!.GetResourceCatalog().Where( r => r.IsText ) )
        {
            State.ViewFor( side, resource.Path ).Zoom = double.IsFinite( choice.Zoom ) ? Math.Clamp( choice.Zoom, .1, 5 ) : 1;
        }

        await RefreshLiveAsync( false );
        GlobalStatus.Text = reset ? "Document paper and zoom reset" : "Document view preferences updated · EPUB content unchanged";
    }

    private bool _updatingZoom;

    private void AttachZoomActions()
    {
        ZoomSlider.PropertyChanged += async ( _, e ) =>
        {
            if ( e.Property == Slider.ValueProperty && !_updatingZoom )
            {
                await ExecuteAsync( "zoom-active" );
            }
        };
    }

    private void UpdateZoomStatus()
    {
        if ( Mockup || Session is null )
            return;
        _updatingZoom = true;
        try
        {
            var available = State.PdfFocused ? Session.Project.PdfBytes is not null : State.ActivePath is not null && Session.BookFor( State.ActiveSide ) is not null;
            var zoom = State.PdfFocused ? _livePdfZoom : State.ActivePath is { } path ? State.ViewFor( State.ActiveSide, path ).Zoom : 1;
            ZoomSlider.IsEnabled = available && !FileWriteInProgress;
            ZoomSlider.Maximum = Math.Max( State.PdfFocused ? 400 : 500, Math.Ceiling( zoom * 100 ) );
            ZoomSlider.Value = zoom * 100;
            ZoomLabel.Text = Math.Round( zoom * 100 ).ToString( CultureInfo.InvariantCulture ) + "%";
            var label = ( State.PdfFocused ? "PDF" : State.ActiveSide.ToString() ) + " zoom · " + ZoomLabel.Text;
            Describe( ZoomSlider, label );
            AutomationProperties.SetName( ZoomLabel, label );
        }
        finally
        {
            _updatingZoom = false;
        }
    }

    private async Task SetActiveZoomAsync( double zoom )
    {
        CaptureWorkspaceReading();
        if ( State.PdfFocused )
        {
            _pdfFitWidth = _pdfFitPage = false;
            _livePdfZoom = Math.Clamp( zoom, .1, 4 );
            ApplyLivePdfZoom();
            RestorePdfReading();
        }
        else if ( State.ActivePath is { } path && Session.BookFor( State.ActiveSide ) is { } book )
        {
            foreach ( var resource in book.GetResourceCatalog().Where( r => r.IsText ) )
            {
                State.ViewFor( State.ActiveSide, resource.Path ).Zoom = Math.Clamp( zoom, .1, 5 );
            }

            await RefreshLiveAsync( false );
        }
        UpdateZoomStatus();
    }
}
