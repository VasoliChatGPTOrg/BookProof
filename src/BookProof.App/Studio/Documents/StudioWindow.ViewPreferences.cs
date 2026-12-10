using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using System.Globalization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string SourceWordWrapCommand = "source-word-wrap";

    private string? SourceWordWrapUnavailable() =>
        !PdfFocused && State.Editor is EditorView.Code or EditorView.Split && State.ActivePath is { } path &&
        Views[ State.ActiveSide ].Editors.ContainsKey( path ) ? null : UiText.SelectATextualBookResourceFirst;

    private void ToggleSourceWordWrap()
    {
        if ( CommandRefused( SourceWordWrapCommand ) )
            return;
        var side = State.ActiveSide;
        var path = State.ActivePath!;
        var view = State.ViewFor( side, path );
        view.SourceWordWrap = !view.SourceWordWrap;
        Views[ side ].Editors[ path ].WordWrap = view.SourceWordWrap;
        UpdateEditorContext();
    }

    private async Task EditSourceViewAsync()
    {
        if ( CommandRefused( "source-view-preferences" ) )
            return;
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
        var choice = await Dialogs.SourceViewAsync( this, current );
        if ( choice is null || _closed )
            return;
        CaptureWorkspaceReading();
        view.SourceFontSize = DocumentViewState.NormalizeFontSize( choice.FontSize );
        view.SourceZoom = DocumentViewState.NormalizeZoom( choice.Zoom );
        view.ShowSourceOverview = choice.Overview;
        view.SourceWordWrap = choice.WordWrap;
        view.SourceIndentationSize = DocumentViewState.NormalizeIndentation( choice.IndentationSize );
        view.SourceTabsToSpaces = choice.TabsToSpaces;
        view.SourceFolding = choice.Folding;
        view.SourceIndentationGuides = choice.Guides;
        view.SourceMatchBrackets = choice.MatchBrackets;
        State.StackedSplits[ side ] = choice.Stacked;
        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = UiText.CodeAndSplitViewPreferencesUpdated;
    }

    private async Task EditPresentationAsync( bool reset )
    {
        if ( CommandRefused( "document-view-preferences" ) )
            return;
        var side = State.ActiveSide;
        var paper = DocumentPresentation.Normalize( State.PresentationFor( side ) );
        var zoom = State.ViewFor( side, State.ActivePath! ).Zoom;
        var choice = reset ? new PresentationChoice( new(), DocumentViewState.DefaultZoom ) : await Dialogs.PresentationAsync( this, paper, zoom );
        if ( choice is null || _closed )
            return;
        CaptureWorkspaceReading();
        State.Presentations[ side ] = DocumentPresentation.Normalize( choice.Paper );
        foreach ( var resource in Session.BookFor( side )!.GetResourceCatalog().Where( r => r.IsText ) )
        {
            State.ViewFor( side, resource.Path ).Zoom = DocumentViewState.NormalizeZoom( choice.Zoom );
        }

        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = reset ? UiText.DocumentPaperAndZoomReset : UiText.DocumentViewPreferencesUpdatedEPUBContentUnchanged;
    }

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
            var label = UiText.Format( UiText.ZoomDescription, State.PdfFocused ? UiText.PDF : SideCaption( State.ActiveSide ), ZoomLabel.Text );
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
        _commandRouter.Register( "view-code", () => SetActiveEditorAsync( EditorView.Code ),
            () => PdfPresentationUnavailable() ?? ( BookSourceSelected && State.ActivePath is not null ? null : UiText.SelectABookSourceFirst ) );
        _commandRouter.Register( "view-split", () => SetActiveEditorAsync( EditorView.Split ), () => PdfPresentationUnavailable() ?? DesignViewUnavailable() );
        _commandRouter.Register( "view-design", () => SetActiveEditorAsync( EditorView.Design ), () => PdfPresentationUnavailable() ?? DesignViewUnavailable() );
        _commandRouter.Register( SourceWordWrapCommand, ToggleSourceWordWrap, SourceWordWrapUnavailable );
        _commandRouter.Register( "source-view-preferences", EditSourceViewAsync,
            () => SelectedSourceBook is { } book && WorkspaceState.IsTextResource( book, State.ActivePath ) ? null : UiText.SelectATextualBookResourceFirst );
        _commandRouter.Register( "document-view-preferences", () => EditPresentationAsync( false ), PresentationUnavailable );
        _commandRouter.Register( "reset-document-view", () => EditPresentationAsync( true ), PresentationUnavailable );
        _commandRouter.Register( "pages",
            async () =>
        {
            State.Flow = DocumentFlow.Pages;
            await RefreshAfterStructureChangeAsync();
        },
            () => PdfPresentationUnavailable() ?? ( !HtmlSourceSelected ? UiText.UseDesignOrSplitInABookSource
                : State.Editor == EditorView.Code ? UiText.PagesAreAvailableInDesignOrSplitViewCode : null ) );
        _commandRouter.Register( "continuous", async () =>
        {
            State.Flow = DocumentFlow.Continuous;
            await RefreshAfterStructureChangeAsync();
        }, () => PdfPresentationUnavailable() ?? BookViewUnavailable() );
        _commandRouter.Register( [ .. PageBreakCommands.Select( command => command.Id ) ], ShowPageBreaksAsync, _ => BookViewUnavailable() );
        _commandRouter.Register( "ruler",
            async () =>
        {
            State.ShowRuler = !State.ShowRuler;
            await RefreshAfterStructureChangeAsync();
        },
            () => PdfPresentationUnavailable() ?? ( !HtmlSourceSelected || State.Editor == EditorView.Code ? UiText.TheRulerIsAvailableInDesignOrSplit : null ) );
        _commandRouter.Register( "current-html", () => SetBookScopeAsync( BookViewScope.CurrentHtml ),
            () => PdfPresentationUnavailable() ?? ( State.Mode == WorkMode.Compare ? UiText.CompareReadsWholeBooks : BookViewUnavailable() ) );
        _commandRouter.Register( "show-formatting",
            async () =>
        {
            State.ShowDirectFormatting = !State.ShowDirectFormatting;
            await RefreshAfterStructureChangeAsync();
        },
            () => BookViewUnavailable() ?? ( Views[ State.ActiveSide ].DesignFlow is null ? UiText.DirectFormattingRequiresDesign : null ) );
        _commandRouter.Register( "show-ocr-diffs",
            async () =>
        {
            // The selected change and the reading positions stay; only the decorations of the compared text change.
            State.ShowOcrDifferences = !State.ShowOcrDifferences;
            await RefreshAfterStructureChangeAsync();
        },
            () => BookViewUnavailable() ?? ( State.Mode != WorkMode.Compare ? UiText.OcrDifferencesRequireCompare
                : Views[ State.ActiveSide ].DesignFlow is null ? UiText.OcrDifferencesRequireDesign : null ) );
        _commandRouter.Register( "show-blocks", ToggleBlockBoundaries,
            () => BookViewUnavailable() ?? ( Views[ State.ActiveSide ].DesignFlow is null ? UiText.BlockBoundariesRequireDesign : null ) );
        _commandRouter.Register( [ "formatting-marks", "whitespace" ], ToggleEditingGuideAsync, _ => BookViewUnavailable() );
        _commandRouter.Register( "entire-epub", () => SetBookScopeAsync( BookViewScope.EntireEpub ), () => PdfPresentationUnavailable() ?? BookViewUnavailable() );
        _commandRouter.Register( "split-scroll-link", ToggleSplitScrolling, SplitScrollingUnavailable );
        _commandRouter.Register( "zoom-active", () => SetActiveZoomAsync( ZoomSlider.Value / DocumentViewState.PercentScale ) );
        _commandRouter.Register( "zoom-reset", () => SetActiveZoomAsync( 1 ) );
    }

    /// <summary>The commands that choose how the book's printed page breaks are drawn.</summary>
    private static readonly ( string Id, PageBreakDisplay Display )[] PageBreakCommands =
    [
        ( "page-breaks-zigzag", PageBreakDisplay.Zigzag ),
        ( "page-breaks-line", PageBreakDisplay.Line ),
        ( "page-breaks-hidden", PageBreakDisplay.Hidden )
    ];

    private async Task ShowPageBreaksAsync( string command )
    {
        State.PageBreaks = PageBreakCommands.Single( entry => entry.Id == command ).Display;
        await RefreshAfterStructureChangeAsync();
    }

    private Book? SelectedSourceBook => PdfFocused ? null : Session.BookFor( State.ActiveSide );

    private bool BookSourceSelected => SelectedSourceBook is not null;

    private bool HtmlSourceSelected => SelectedSourceBook?.FindDocument( State.ActivePath ) is not null;

    private string? BookViewUnavailable() => BookSourceSelected ? null : UiText.SelectABookSourceFirst;

    /// <summary>
    /// The one refusal of the EPUB editor and presentation commands while the read-only PDF has focus, which has its own page
    /// controls (TD-84, proposed in #527). The commands' availability reports it, so the palette, the disabled state and
    /// execution give the same reason.
    /// </summary>
    private string? PdfPresentationUnavailable() => PdfFocused ? UiText.SelectAnEPUBSourceToChangeItsEditorOr : null;

    private string? DesignViewUnavailable() => HtmlSourceSelected ? null : UiText.SelectAnHTMLXHTMLBookDocumentFirst;

    private string? PresentationUnavailable() => HtmlSourceSelected ? null : UiText.SelectAnHTMLXHTMLBookSourceFirst;
}
