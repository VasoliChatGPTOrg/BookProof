using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _updatingZoom = new();

    private void AttachZoomActions()
    {
        ZoomSlider.PropertyChanged += ( _, e ) => Events.Start( async () =>
        {
            if ( e.Property == RangeBase.ValueProperty && !_updatingZoom.Suppressed )
            {
                await ExecuteAsync( "zoom-active" );
            }
        } );
    }

    private void UpdateZoomStatus()
    {
        using ( _updatingZoom.Enter() )
        {
            var available = State.PdfFocused ? !Session.Project.PdfContent.IsDefault : State.ActivePath is not null && Session.BookFor( State.ActiveSide ) is not null;
            var zoom = State.PdfFocused ? State.PdfView.Zoom :
                State.ActivePath is { } path ? UniformZoomFor( State.ActiveSide, path ) ?? State.ViewFor( State.ActiveSide, path ).Zoom : 1;
            ZoomSlider.IsEnabled = available && !FileWriteInProgress;
            var maximum = State.PdfFocused ? PdfViewState.MaximumZoom : DocumentViewState.MaximumZoom;
            ZoomSlider.Maximum = Math.Max( maximum * DocumentViewState.PercentScale, Math.Ceiling( zoom * DocumentViewState.PercentScale ) );
            ZoomSlider.Value = zoom * DocumentViewState.PercentScale;
            ZoomLabel.Text = Math.Round( zoom * DocumentViewState.PercentScale ).ToString( CultureInfo.InvariantCulture ) + "%";
            var label = UiText.Format( UiText.ZoomDescription, State.PdfFocused ? UiText.PDF : UiText.Caption( State.ActiveSide ), ZoomLabel.Text );
            Describe( ZoomSlider, label );
            AutomationProperties.SetName( ZoomLabel, label );
        }
    }

    private async Task SetActiveZoomAsync( double zoom )
    {
        CaptureWorkspaceReading();
        if ( State.PdfFocused )
        {
            SetManualPdfZoom( zoom );
            RestorePdfReading();
        }
        else if ( State.ActivePath is { } path && Session.BookFor( State.ActiveSide ) is { } book )
        {
            var normalized = DocumentViewState.NormalizeZoom( zoom );
            if ( UniformZoomFor( State.ActiveSide, path ) is not null )
            {
                State.UniformComparison = State.UniformComparison with
                {
                    Zoom = normalized
                };
            }
            else
            {
                foreach ( var resource in book.GetResourceCatalog().Where( r => r.IsText ) )
                {
                    State.ViewFor( State.ActiveSide, resource.Path ).Zoom = normalized;
                }
            }

            await RefreshAfterDraftEditAsync();
        }
        UpdateZoomStatus();
    }

    private void RegisterDocumentViewCommands()
    {
        DocumentViewCommands commands = new( () => TabSession, () => PdfFocused, ( side, path ) => Views[ side ].Editors.ContainsKey( path ), UiText.Lookup );
        commands.Register( _commandRouter,
            new(
                choice => Dialogs.SourceViewAsync( this, choice ),
                ( paper, zoom ) => Dialogs.PresentationAsync( this, paper, zoom ),
                CaptureWorkspaceReading,
                RefreshAfterDraftEditAsync,
                message => GlobalStatus.Text = message,
                ApplyWrap,
                SetActiveEditorAsync ) );
        DocumentFlowCommands flow = new( () => TabSession, () => PdfFocused, () => Views[ State.ActiveSide ].DesignFlow is not null, UiText.Lookup );
        flow.Register( _commandRouter, new( RefreshAfterStructureChangeAsync, SetBookScopeAsync, ApplyBoundaries, ApplyEditingGuides,
            message => GlobalStatus.Text = message ) );
        _commandRouter.Register( "split-scroll-link", ToggleSplitScrolling, SplitScrollingUnavailable );
        _commandRouter.Register( "zoom-active", () => SetActiveZoomAsync( ZoomSlider.Value / DocumentViewState.PercentScale ) );
        _commandRouter.Register( "zoom-reset", () => SetActiveZoomAsync( 1 ) );
    }

    private Book? SelectedSourceBook => PdfFocused ? null : Session.BookFor( State.ActiveSide );

    private bool BookSourceSelected => SelectedSourceBook is not null;

    private bool HtmlSourceSelected => SelectedSourceBook?.FindDocument( State.ActivePath ) is not null;

    private string? BookViewUnavailable() => BookSourceSelected ? null : UiText.SelectABookSourceFirst;

    private string? DesignViewUnavailable() => HtmlSourceSelected ? null : UiText.SelectAnHTMLXHTMLBookDocumentFirst;

    private void ApplyWrap( BookSide side, string path, bool wrap )
    {
        Views[ side ].Editors[ path ].WordWrap = wrap;
        UpdateEditorContext();
    }
}
